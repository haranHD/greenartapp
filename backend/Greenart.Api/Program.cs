using Greenart.Api.Services.Memberships;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Greenart.Api.Authorization;
using Greenart.Api.Configuration;
using Greenart.Api.Data;
using Greenart.Api.Middleware;
using Greenart.Api.Models;
using Greenart.Api.Services.Admin;
using Greenart.Api.Services.AI;
using Greenart.Api.Services.Auth;
using Greenart.Api.Services.Location;
using Greenart.Api.Services.Marketplace;
using Greenart.Api.Services.Payments;
using Microsoft.AspNetCore.DataProtection;
using Greenart.Api.Services.Properties;
using Greenart.Api.Services.Research;
using Greenart.Api.Services.Sellers;
using Greenart.Api.Services.Valuation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

// Load root .env before creating the WebApplicationBuilder so environment configuration is available to DI.
EnvLoader.LoadNearestDotEnv();

var builder = WebApplication.CreateBuilder(args);
// Phase 1 never starts or verifies store purchases, including via legacy routes.
builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?> {
    ["PREMIUM_CHECKOUT_APPROVED"]="false", ["PREMIUM_VERIFICATION_ENABLED"]="false", ["VALUATION_CHECKOUT_APPROVED"]="false" });

var portEnv = Environment.GetEnvironmentVariable("PORT");
var urlsEnv = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
if (string.IsNullOrWhiteSpace(urlsEnv))
{
    var port = int.TryParse(portEnv, out var parsedPort) && parsedPort > 0 ? parsedPort : 5039;
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

var aiOptions = Greenart.Api.Configuration.ConfigurationExtensions.BindAiOptions(builder.Configuration);
var landResearchOptions = Greenart.Api.Configuration.ConfigurationExtensions.BindLandResearchOptions(builder.Configuration);
if (landResearchOptions.UsesTavily)
    aiOptions.WebSearchEnabled = false;
var googleMapsOptions = Greenart.Api.Configuration.ConfigurationExtensions.BindGoogleMapsOptions(builder.Configuration);
var authOptions = Greenart.Api.Configuration.ConfigurationExtensions.BindAuthOptions(builder.Configuration);
var postgresConnectionString = Greenart.Api.Configuration.ConfigurationExtensions.BuildPostgresConnectionString(builder.Configuration);

builder.Services.AddSingleton(aiOptions);
builder.Services.AddSingleton(landResearchOptions);
builder.Services.AddSingleton(Microsoft.Extensions.Options.Options.Create(googleMapsOptions));
builder.Services.AddSingleton(authOptions);

// Database connectivity (read-only/health-checked; never calls EnsureCreated or destructive migrations)
if (!string.IsNullOrWhiteSpace(postgresConnectionString))
{
    builder.Services.AddDbContext<GreenartDbContext>(options =>
        options.UseNpgsql(postgresConnectionString, npgsql => npgsql.UseNetTopologySuite()));
    builder.Services.AddSingleton(sp => new DatabaseHealthService(sp, true));
}
else
{
    builder.Services.AddSingleton(sp => new DatabaseHealthService(sp, false));
}

// HTTP clients and domain services
// Google geocoding requests include the server key and location inputs in the URL.
builder.Services.AddHttpClient<ILocationService, LocationService>().RemoveAllLoggers();
builder.Services.AddHttpClient<ILocalityService, LocalityService>().RemoveAllLoggers();
builder.Services.AddHttpClient<IAreaContextService, AreaContextService>().RedactLoggedHeaders(_ => true);
builder.Services.AddHttpClient<OpenAiValuationProvider>(c => c.Timeout = Timeout.InfiniteTimeSpan)
    .RedactLoggedHeaders(_ => true);
builder.Services.AddHttpClient<ClaudeValuationProvider>(c =>
{
    c.Timeout = Timeout.InfiniteTimeSpan;
    c.MaxResponseContentBufferSize = 2 * 1024 * 1024;
}).RedactLoggedHeaders(_ => true)
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient<ILandResearchProvider, TavilyLandResearchProvider>(c =>
{
    c.BaseAddress = new Uri("https://api.tavily.com/");
    c.Timeout = Timeout.InfiniteTimeSpan;
    c.MaxResponseContentBufferSize = 1024 * 1024;
}).RedactLoggedHeaders(_ => true)
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

builder.Services.AddSingleton<IValuationPromptService, ValuationPromptService>();
builder.Services.AddScoped<IAiProviderSelector, AiProviderSelector>();
builder.Services.AddScoped<ValuationService>();
builder.Services.AddSingleton<ValuationCachePolicy>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddMemoryCache();
builder.Services.AddScoped<ValuationUsageService>();
var membershipPolicy = new MembershipPolicy(builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Memberships:EnableSimulation"));
builder.Services.AddSingleton(membershipPolicy);
builder.Services.AddScoped<MembershipAccessService>();
builder.Services.AddScoped<MembershipService>();
builder.Services.AddScoped<MembershipAuditService>();
builder.Services.AddSingleton<RecoveryEmailQueue>();
builder.Services.AddHostedService(services => services.GetRequiredService<RecoveryEmailQueue>());
builder.Services.AddScoped<IStorePurchaseVerifier, StorePurchaseVerifier>();
builder.Services.AddScoped<IPlaySubscriptionVerifier, StorePurchaseVerifier>();
builder.Services.AddScoped<PremiumSubscriptionService>();
builder.Services.AddSingleton<PlayNotificationAuthentication>();
builder.Services.AddScoped<ValuationPaymentService>();
builder.Services.AddHostedService<ValuationPaymentReconciler>();
builder.Services.AddHttpClient("StoreBilling", client => client.Timeout = TimeSpan.FromSeconds(12))
    .RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
var paymentProtection = builder.Services.AddDataProtection().SetApplicationName("Greenart");
if (builder.Configuration["VALUATION_PAYMENT_KEY_RING"] is { Length: > 0 } keyRing)
    paymentProtection.PersistKeysToFileSystem(new DirectoryInfo(keyRing));
var persistentValuations = aiOptions.ValuationStorageEnabled &&
    (!landResearchOptions.UsesTavily || new LandSourceRegistry(landResearchOptions).AllowsDerivedValuationStorage());
var refreshOptions = new ValuationRefreshOptions(builder.Configuration);
builder.Services.AddSingleton(refreshOptions);
builder.Services.AddSingleton<MonthlyValuationBudget>();
builder.Services.AddScoped<PersistentValuationService>(services => new(
    services.GetService<GreenartDbContext>(), services.GetRequiredService<ValuationCachePolicy>(),
    services.GetRequiredService<ValuationService>(), services.GetRequiredService<TimeProvider>(),
    services.GetRequiredService<IHostApplicationLifetime>(), services.GetRequiredService<ILogger<PersistentValuationService>>(),
    refreshOptions, services.GetRequiredService<MonthlyValuationBudget>()));
builder.Services.AddScoped<IValuationService>(services => persistentValuations
    ? services.GetRequiredService<PersistentValuationService>() : services.GetRequiredService<ValuationService>());
if (persistentValuations && refreshOptions.Enabled && !string.IsNullOrWhiteSpace(postgresConnectionString))
    builder.Services.AddHostedService<MonthlyValuationWorker>();
var emailProvider = builder.Configuration["EMAIL_PROVIDER"]?.Trim().ToLowerInvariant();
switch (emailProvider)
{
    case "resend":
        builder.Services.AddHttpClient<IEmailSender, ResendEmailSender>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(10);
            client.MaxResponseContentBufferSize = 64 * 1024;
        }).RedactLoggedHeaders(_ => true)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        break;
    case null or "" or "smtp" or "gmail":
        builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
        break;
    default:
        throw new InvalidOperationException("EMAIL_PROVIDER must be SMTP or Resend.");
}
builder.Services.AddHttpClient("GoogleIdentity").RemoveAllLoggers();
builder.Services.AddSingleton<AppleIdentity>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ISellerService, SellerService>();
if (builder.Configuration.GetValue<bool>("SellerPush:Enabled") && !string.IsNullOrWhiteSpace(postgresConnectionString))
{
    builder.Services.AddHttpClient("SellerPush", client =>
    {
        client.BaseAddress = new Uri("https://exp.host/--/api/v2/push/");
        client.Timeout = TimeSpan.FromSeconds(10);
        var access = builder.Configuration["SellerPush:AccessToken"];
        if (!string.IsNullOrWhiteSpace(access))
            client.DefaultRequestHeaders.Authorization = new("Bearer", access);
    }).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
    builder.Services.AddHostedService<SellerPushWorker>();
}
builder.Services.AddScoped<IPropertyService, PropertyService>();
builder.Services.AddScoped<IMarketplaceInteractionService, MarketplaceInteractionService>();
builder.Services.AddSingleton<IAdminSecurityAuditStore, AdminSecurityAuditStore>();
builder.Services.AddScoped<IAdminOperationsService, AdminOperationsService>();
builder.Services.AddSingleton<IAuthorizationHandler, ActiveAdministratorHandler>();
builder.Services.AddScoped<IAuthorizationHandler, ActiveValuationAccountHandler>();

// Authentication & Authorization (Production requires valid JWT; Development allows isolated local testing)
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = authOptions.JwtIssuer,
            ValidateAudience = true,
            ValidAudience = authOptions.JwtAudience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = !string.IsNullOrWhiteSpace(authOptions.JwtSecretKey),
            IssuerSigningKey = string.IsNullOrWhiteSpace(authOptions.JwtSecretKey)
                ? null
                : new SymmetricSecurityKey(Encoding.UTF8.GetBytes(authOptions.JwtSecretKey))
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy("CustomerPolicy", policy => policy.RequireAuthenticatedUser()
        .Requirements.Add(new ActiveValuationAccountRequirement()))
    .AddPolicy("AdministratorPolicy", policy => policy.Requirements.Add(new ActiveAdministratorRequirement()))
    .AddPolicy("ValuationAccessPolicy", policy => policy
        .RequireAuthenticatedUser()
        .Requirements.Add(new ActiveValuationAccountRequirement()));

// Rate limiting for valuation and authentication endpoints
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == "EstimatesRateLimit"
            ? RateLimitPartition.GetFixedWindowLimiter("valuations", _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            })
            : RateLimitPartition.GetNoLimiter("other-endpoints"));
    options.AddPolicy("EstimatesRateLimit", context =>
    {
        var subject = context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.User.FindFirstValue("sub");
        return RateLimitPartition.GetFixedWindowLimiter(
            subject is null ? $"ip:{context.Connection.RemoteIpAddress}" : $"user:{subject}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });
    options.AddFixedWindowLimiter("AuthRateLimit", limiter =>
    {
        limiter.PermitLimit = 15;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });
});

// CORS
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        if (authOptions.AllowedCorsOrigins.Length > 0)
        {
            policy.WithOrigins(authOptions.AllowedCorsOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
        }
        else if (builder.Environment.IsDevelopment())
        {
            policy.SetIsOriginAllowed(origin =>
                    Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
                    (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                     uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)))
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
        }
    });
});

builder.Services.AddControllers(options => options.Conventions.Add(new Greenart.Api.Controllers.MembershipRoutes(membershipPolicy.Development)))
    .ConfigureApiBehaviorOptions(options => options.SuppressConsumesConstraintForFormFileParameters = true)
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "GreenArt Properties API",
        Version = "v1",
        Description = "AI-powered land market intelligence and area valuation backend."
    });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter JWT Bearer token."
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

app.UseMiddleware<GlobalExceptionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();

if (await LandSourceCommand.TryRunAsync(args, app.Services, app.Lifetime.ApplicationStopping))
    return;

if (args.Contains("--provision-admin", StringComparer.OrdinalIgnoreCase))
{
    await ProvisionAdminFromCliAsync(app.Services, args);
    return;
}

try
{
    app.Run();
}
catch (IOException ex) when (ex.Message.Contains("address already in use", StringComparison.OrdinalIgnoreCase))
{
    app.Logger.LogCritical("Configured port is already in use. Stop the existing process or choose another PORT.");
    Environment.ExitCode = 1;
}

static async Task ProvisionAdminFromCliAsync(IServiceProvider services, string[] cliArgs)
{
    string? email = null;
    string? fullName = null;
    for (var i = 0; i < cliArgs.Length - 1; i++)
    {
        if (cliArgs[i].Equals("--email", StringComparison.OrdinalIgnoreCase)) email = cliArgs[i + 1];
        if (cliArgs[i].Equals("--name", StringComparison.OrdinalIgnoreCase)) fullName = cliArgs[i + 1];
    }

    var password = Environment.GetEnvironmentVariable("GREENART_ADMIN_PASSWORD");
    if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
    {
        Console.Error.WriteLine("Usage: GREENART_ADMIN_PASSWORD=<strong-password> dotnet run -- --provision-admin --email <admin@domain> [--name \"Admin Name\"]");
        Environment.ExitCode = 1;
        return;
    }

    var normalizedEmail = email.Trim().ToLowerInvariant();
    using var scope = services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<GreenartDbContext>();
    if (await db.Users.AnyAsync(u => u.Email.ToLower() == normalizedEmail))
    {
        Console.Error.WriteLine("An account with this email already exists. Aborting duplicate provisioning.");
        Environment.ExitCode = 1;
        return;
    }

    var (hash, salt) = AuthService.HashPassword(password);
    var admin = new UserEntity
    {
        Id = Guid.NewGuid(),
        Email = normalizedEmail,
        FullName = string.IsNullOrWhiteSpace(fullName) ? "GreenArt Administrator" : fullName.Trim(),
        GoogleSubjectId = $"local:{Guid.NewGuid():N}",
        Role = UserRole.Administrator,
        AccountStatus = AccountStatus.Active,
        IsEmailVerified = true,
        IsSellerVerified = false,
        SellerType = SellerType.IndividualOwner,
        PasswordHash = hash,
        PasswordSalt = salt,
        CreatedAtUtc = DateTime.UtcNow
    };
    db.Users.Add(admin);
    await db.SaveChangesAsync();
    Console.WriteLine($"Provisioned active administrator account ({admin.Id}).");
}

public partial class Program { }

