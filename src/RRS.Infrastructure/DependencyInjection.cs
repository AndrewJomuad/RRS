using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;
using RRS.Infrastructure.Jobs;
using RRS.Infrastructure.Services;

namespace RRS.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddRrsInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        // Microsoft SQL Server 2022 is the ONLY supported database provider.
        // There is deliberately no fallback: a missing connection string fails fast at
        // startup instead of silently switching to another database engine.
        var connectionString = config.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection is not configured. " +
                "RRS requires Microsoft SQL Server 2022; no other provider is supported.");
        }

        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
            {
                sql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null);
                sql.CommandTimeout(60);
                sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
            }));

        services.AddIdentity<AppUser, AppRole>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireNonAlphanumeric = true;

                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = false;

                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/Account/Login";
            options.LogoutPath = "/Account/Logout";
            options.AccessDeniedPath = "/Account/AccessDenied";
            options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
            options.SlidingExpiration = true;
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.Cookie.Name = "RRS.Auth";
        });

        services.AddMemoryCache();
        services.AddHttpContextAccessor();

        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IPricingService, PricingService>();
        services.AddScoped<IAvailabilityService, AvailabilityService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IReservationService, ReservationService>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IFrontDeskService, FrontDeskService>();
        services.AddScoped<IHoldService, HoldService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IExportService, ExportService>();

        var gatewaySecret = config["Payment:SandboxSecret"] ?? "rrs-sandbox-secret-change-me";
        services.AddScoped<IPaymentGateway>(sp =>
            new SandboxPaymentGateway(gatewaySecret, sp.GetRequiredService<ILogger<SandboxPaymentGateway>>()));

        var outbox = Path.Combine(AppContext.BaseDirectory, "outbox");
        services.AddScoped<IEmailSender>(sp =>
            new FileOutboxEmailSender(sp.GetRequiredService<ILogger<FileOutboxEmailSender>>(), Path.Combine(outbox, "email")));
        services.AddScoped<ISmsSender>(sp =>
            new FileOutboxSmsSender(sp.GetRequiredService<ILogger<FileOutboxSmsSender>>(), Path.Combine(outbox, "sms")));

        if (config.GetValue("BackgroundJobs:Enabled", true))
        {
            services.AddHostedService<HoldExpiryJob>();
            services.AddHostedService<NotificationDispatchJob>();
            services.AddHostedService<CheckInReminderJob>();
        }

        return services;
    }
}
