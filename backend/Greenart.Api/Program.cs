using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Greenart.Api.Configuration;
using Greenart.Api.Data;
using Greenart.Api.Middleware;
using Greenart.Api.Services.Admin;
using Greenart.Api.Services.AI;
using Greenart.Api.Services.Auth;
using Greenart.Api.Services.Location;
using Greenart.Api.Services.Marketplace;
using Greenart.Api.Services.Properties;
using Greenart.Api.Services.Sellers;
using Greenart.Api.Services.Valuation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

// Load root .env before creating the WebApplicationBuilder so environment configuration is available to DI.
EnvLoader.LoadNearestDotEnv();

var builder = WebApplication.CreateBuilder(args);

var portEnv = Environment.GetEnvironmentVariable("PORT");
var urlsEnv = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
if (string.IsNullOrWhiteSpace(urlsEnv))
{
    var port = int.TryParse(portEnv, out var parsedPort) && parsedPort > 0 ? parsedPort : 5039;
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

var aiOptions = Greenart.Api.Configuration.ConfigurationExtensions.BindAiOptions(builder.Configuration);
var googleMapsOptions = Greenart.Api.Configuration.ConfigurationExtensions.BindGoogleMapsOptions(builder.Configuration);
var authOptions = Greenart.Api.Configuration.ConfigurationExtensions.BindAuthOptions(builder.Configuration);
var postgresConnectionString = Greenart.Api.Configuration.ConfigurationExtensions.BuildPostgresConnectionString(builder.Configuration);

builder.Services.AddSingleton(aiOptions);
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
builder.Services.AddHttpClient<ILocationService, LocationService>();
builder.Services.AddHttpClient<ILocalityService, LocalityService>();
builder.Services.AddHttpClient<IAreaContextService, AreaContextService>();
builder.Services.AddHttpClient<OpenAiValuationProvider>(c => c.Timeout = Timeout.InfiniteTimeSpan);
builder.Services.AddHttpClient<ClaudeValuationProvider>(c => c.Timeout = Timeout.InfiniteTimeSpan);

builder.Services.AddSingleton<IValuationPromptService, ValuationPromptService>();
builder.Services.AddScoped<IAiProviderSelector, AiProviderSelector>();
builder.Services.AddScoped<IValuationService, ValuationService>();
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ISellerService, SellerService>();
builder.Services.AddScoped<IPropertyService, PropertyService>();
builder.Services.AddScoped<IMarketplaceInteractionService, MarketplaceInteractionService>();
builder.Services.AddScoped<IAdminOperationsService, AdminOperationsService>();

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
    .AddPolicy("CustomerPolicy", policy => policy.RequireAuthenticatedUser())
    .AddPolicy("AdministratorPolicy", policy => policy.RequireRole("Administrator"))
    .AddPolicy("ValuationAccessPolicy", policy =>
    {
        if (builder.Environment.IsDevelopment())
        {
            policy.RequireAssertion(_ => true);
        }
        else
        {
            policy.RequireAuthenticatedUser();
        }
    });

// Rate limiting for valuation and authentication endpoints
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("EstimatesRateLimit", limiter =>
    {
        limiter.PermitLimit = 20;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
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
                .AllowAnyMethod();
        }
        else
        {
            policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
        }
    });
});

builder.Services.AddControllers()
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
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

try
{

    app.Run();
}
catch (IOException ex) when (ex.Message.Contains("address already in use", StringComparison.OrdinalIgnoreCase))
{
    app.Logger.LogCritical("Configured port is already in use. Stop the existing process or choose another PORT.");
    Environment.ExitCode = 1;
}

public partial class Program { }

