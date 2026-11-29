# Deployment Guide — RRS

Deploying the Room Reservation System to a Windows web server with IIS, or to a Linux host with
Kestrel behind a reverse proxy.

---

## 1. Build a release package

```powershell
dotnet publish src/RRS.Web/RRS.Web.csproj -c Release -o .\publish
```

The output in `.\publish` is self-contained enough to run with the ASP.NET Core 8 runtime installed
on the server. For a server without the runtime:

```powershell
dotnet publish src/RRS.Web/RRS.Web.csproj -c Release -r win-x64 --self-contained true -o .\publish
```

---

## 2. IIS (Windows Server)

### 2.1 Prerequisites

- **ASP.NET Core 8 Hosting Bundle** (installs the runtime *and* the IIS module)
- IIS with the **Web Server (IIS)** role and **WebSocket Protocol** if you want live updates
- SQL Server 2022 reachable from the web server

### 2.2 Create the site

1. Copy `.\publish` to `C:\inetpub\rrs`.
2. Grant the app pool identity **read** on that folder, and **modify** on a logs folder if you log
   to disk.
3. IIS Manager → **Add Website**: physical path `C:\inetpub\rrs`, binding `https` on 443 with a
   certificate, application pool **.NET CLR version: No Managed Code**.
4. Set the app pool to **ApplicationPoolIdentity** and enable **Preload Enabled**.

### 2.3 Environment variables

Set these on the app pool (Configuration Editor → `system.webServer/aspNetCore` →
`environmentVariables`) rather than editing `appsettings.json` on the server:

| Variable | Value |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__DefaultConnection` | your SQL Server connection string |
| `Rrs__SeedDemoData` | `false` |
| `Rrs__Smtp__Host` / `__User` / `__Password` | your SMTP relay |
| `Rrs__Sms__ApiKey` | your SMS provider key |

Double underscores are the environment-variable form of the `:` separator.

### 2.4 HTTPS and HSTS

The app calls `UseHsts()` and `UseHttpsRedirection()` outside Development. Bind a real certificate;
do not run production over plain HTTP. TLS 1.2+ is enforced by the OS — disable TLS 1.0/1.1 in the
registry (`SCHANNEL\Protocols`).

---

## 3. Linux (Kestrel + nginx)

```bash
dotnet publish src/RRS.Web/RRS.Web.csproj -c Release -o /var/www/rrs
```

`/etc/systemd/system/rrs.service`:

```ini
[Unit]
Description=RRS Room Reservation System
After=network.target

[Service]
WorkingDirectory=/var/www/rrs
ExecStart=/usr/bin/dotnet /var/www/rrs/RRS.Web.dll
Restart=always
RestartSec=10
SyslogIdentifier=rrs
User=www-data
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=ASPNETCORE_URLS=http://127.0.0.1:5000
Environment=ConnectionStrings__DefaultConnection=Server=...;Database=RRS;...
Environment=Rrs__SeedDemoData=false

[Install]
WantedBy=multi-user.target
```

```bash
sudo systemctl enable --now rrs
```

nginx reverse proxy:

```nginx
server {
    listen 443 ssl http2;
    server_name rrs.example.com;

    ssl_certificate     /etc/ssl/certs/rrs.crt;
    ssl_certificate_key /etc/ssl/private/rrs.key;
    ssl_protocols       TLSv1.2 TLSv1.3;

    location / {
        proxy_pass         http://127.0.0.1:5000;
        proxy_http_version 1.1;
        proxy_set_header   Host              $host;
        proxy_set_header   X-Forwarded-For   $proxy_add_x_forwarded_for;
        proxy_set_header   X-Forwarded-Proto $scheme;
    }
}
```

The app reads `X-Forwarded-For`/`-Proto` (forwarded headers are enabled), so client IPs in the audit
log are correct behind the proxy.

---

## 4. Database

Follow `docs/DATABASE_SETUP.md`. In production:

- Run `database/01_create_database.sql` as sysadmin, then let the app apply migrations, **or** apply
  `database/02_schema_and_migrations.sql` yourself and set `Database:MigrateOnStartup` to `false`.
- Run `database/03_reference_data.sql` for roles, settings, room types and templates.
- Run `database/04_views_and_reporting.sql` for the reporting views.
- Run the `DENY UPDATE/DELETE` block from `05_integrity_and_maintenance.sql` to make the audit log
  append-only at the database level.
- Change the `rrs_app` password from the default before going live.

---

## 5. Background jobs

Three hosted services start with the app — no separate scheduler needed:

| Job | Interval | Purpose |
|---|---|---|
| Hold expiry | 20 s | Releases inventory holds past their 10-minute window |
| Notification dispatch | 30 s | Sends queued email/SMS with retry and exponential backoff |
| Check-in reminder | hourly (first run after 45 s) | Queues the 24-hour check-in reminder for Confirmed reservations |

If you run **more than one instance**, only one should run the jobs, or the jobs must be made
idempotent across instances. The simplest approach is a single instance, or an app-setting flag that
disables the hosted services on all but one node.

---

## 6. Health and monitoring

| Endpoint | Purpose |
|---|---|
| `/health` | Liveness + database connectivity. Point your load balancer here. |
| `/swagger` | API documentation (disable in production if you prefer) |

Logs are structured (Serilog) and written to console and a rolling file. Ship them to your log
platform. **Card data is never logged** — the payment layer stores only token, brand and last four
digits, and the audit log masks PII.

---

## 7. Post-deployment checklist

- [ ] `ASPNETCORE_ENVIRONMENT=Production`
- [ ] `Rrs:SeedDemoData=false` — no demo accounts or sample reservations
- [ ] Admin password changed from `Admin@12345`
- [ ] `rrs_app` SQL password changed from the default
- [ ] HTTPS bound with a valid certificate; HTTP redirects
- [ ] `TrustServerCertificate` removed from the connection string
- [ ] SMTP and SMS credentials configured, and a test notification received
- [ ] Payment gateway switched from `Sandbox` to the live adapter with real credentials
- [ ] Backup job scheduled: full nightly, log every 15 minutes
- [ ] `vw_ReservationIntegrity` returns zero rows
- [ ] `/health` returns 200
- [ ] Audit log `DENY UPDATE/DELETE` applied

---

## 8. Scaling notes

The brief targets 2,000 concurrent users and 20,000 bookings/day. Nothing here has been load-tested,
so treat these as design notes, not measured claims:

- **Double-booking prevention is a conditional `UPDATE` on `RoomNightInventories`** inside a
  transaction, with a unique index as a backstop. This is the correct pattern for high concurrency
  and does not rely on application-level locking.
- `READ_COMMITTED_SNAPSHOT` is enabled, so readers do not block the reservation engine.
- Money aggregates run server-side (`SUM` over `decimal`), so reports do not pull rows into memory.
- Indexes cover the hot paths: reservation dates, status, confirmation number, room/night inventory.
- For horizontal scale, move the background jobs to a single worker and put the app behind a load
  balancer with sticky sessions (or use a distributed cache for data protection keys).
