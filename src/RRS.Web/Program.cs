using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure;
using RRS.Infrastructure.Data;
using RRS.Web.Middleware;
using RRS.Web.Services;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// ---------- Logging ----------
builder.Host.UseSerilog((ctx, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("logs/rrs-.log", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14));

// ---------- Services ----------
builder.Services.AddRrsInfrastructure(builder.Configuration);

builder.Services.AddControllersWithViews(options =>
{
    // Every state-changing POST must carry a valid antiforgery token.
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
})
.AddJsonOptions(o => o.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase);

builder.Services.AddRazorPages();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "Room Reservation System API",
        Version = "v1",
        Description = "REST API for the RRS guest website and back office."
    });
    c.AddSecurityDefinition("ApiKey", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
    {
        Name = "X-Api-Key",
        In = Microsoft.OpenApi.Models.ParameterLocation.Header,
        Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
        Description = "API key configured in appsettings (Api:Key)."
    });
});

// ---------- Authorization policies (enforced server-side) ----------
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(Policies.StaffOnly, p => p.RequireRole(Roles.Staff));
    options.AddPolicy(Policies.AgentOrAbove, p => p.RequireRole(Roles.ReservationAgent, Roles.FrontDesk, Roles.Manager, Roles.Administrator));
    options.AddPolicy(Policies.FrontDeskOrAbove, p => p.RequireRole(Roles.FrontDesk, Roles.Manager, Roles.Administrator));
    options.AddPolicy(Policies.ManagerOrAdmin, p => p.RequireRole(Roles.Manager, Roles.Administrator));
    options.AddPolicy(Policies.AdminOnly, p => p.RequireRole(Roles.Administrator));
});

builder.Services.AddScoped<IClaimsTransformation, RoleClaimsTransformation>();
builder.Services.AddScoped<CurrentUserService>();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o =>
{
    o.IdleTimeout = TimeSpan.FromMinutes(30);
    o.Cookie.HttpOnly = true;
    o.Cookie.IsEssential = true;
    o.Cookie.Name = "RRS.Session";
});
builder.Services.AddHttpContextAccessor();

builder.Services.AddAntiforgery(o =>
{
    o.Cookie.Name = "RRS.Csrf";
    o.HeaderName = "X-CSRF-TOKEN";
});

builder.Services.AddHsts(o =>
{
    o.MaxAge = TimeSpan.FromDays(365);
    o.IncludeSubDomains = true;
});

builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database");

var app = builder.Build();

// ---------- Pipeline ----------
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseSerilogRequestLogging();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseStatusCodePagesWithReExecute("/Home/StatusCode", "?code={0}");

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<SessionTimeoutMiddleware>();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "RRS API v1");
    c.RoutePrefix = "api/docs";
});

app.MapControllerRoute(name: "areas", pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}");
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapRazorPages();
app.MapHealthChecks("/health");

// ---------- Migrate + seed ----------
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var log = services.GetRequiredService<ILogger<Program>>();
    try
    {
        var db = services.GetRequiredService<AppDbContext>();

        if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
        {
            await db.Database.MigrateAsync();
        }

        var users = services.GetRequiredService<UserManager<AppUser>>();
        var roles = services.GetRequiredService<RoleManager<AppRole>>();
        await DbSeeder.SeedAsync(db, users, roles, log,
            app.Configuration.GetValue("SeedDemoData", true));
        log.LogInformation("Database ready: {Database} on {Server}",
            db.Database.GetDbConnection().Database, db.Database.GetDbConnection().DataSource);
    }
    catch (Exception ex)
    {
        // RRS is SQL Server only. If the database cannot be reached we stop here with a
        // clear message rather than starting a server that would answer every request with
        // an error — and we never fall back to another database engine.
        log.LogCritical(ex, "Database initialisation failed. RRS requires Microsoft SQL Server 2022.");

        var cs = app.Configuration.GetConnectionString("DefaultConnection") ?? "(not configured)";
        var server = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(cs).DataSource;

        Console.Error.WriteLine();
        Console.Error.WriteLine("================================================================");
        Console.Error.WriteLine(" RRS could not start: the SQL Server database is not reachable.");
        Console.Error.WriteLine("================================================================");
        Console.Error.WriteLine($" Server   : {server}");
        Console.Error.WriteLine($" Error    : {ex.GetBaseException().Message}");
        Console.Error.WriteLine();
        Console.Error.WriteLine(" Check that:");
        Console.Error.WriteLine("   1. SQL Server 2022 is running and TCP/IP is enabled.");
        Console.Error.WriteLine("   2. ConnectionStrings:DefaultConnection in appsettings.json is correct.");
        Console.Error.WriteLine("   3. The database exists (run database/01_create_database.sql) or the");
        Console.Error.WriteLine("      login has permission to create it.");
        Console.Error.WriteLine("   4. The login can authenticate (see database/01_create_database.sql).");
        Console.Error.WriteLine("================================================================");
        Console.Error.WriteLine();

        return 1;
    }
}

app.Run();
return 0;

public partial class Program { }
