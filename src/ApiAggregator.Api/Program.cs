using System.Text;
using System.Text.Json.Serialization;
using ApiAggregator.Api.Auth;
using ApiAggregator.Api.Infrastructure;
using ApiAggregator.Api.Options;
using ApiAggregator.Api.Services;
using ApiAggregator.Api.Sources;
using ApiAggregator.Api.Stats;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers().AddJsonOptions(o =>
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddMemoryCache();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.Configure<CacheOptions>(builder.Configuration.GetSection("Cache"));
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));
builder.Services.Configure<StatsOptions>(builder.Configuration.GetSection("Stats"));
builder.Services.AddSingleton<ApiStatsStore>();
builder.Services.AddSingleton<KeyedAsyncLock>();
builder.Services.AddSingleton<ITokenService, TokenService>();
builder.Services.AddScoped<IAggregationService, AggregationService>();
builder.Services.AddHostedService<PerformanceAnomalyService>();

// External APIs. Each one gets a typed HttpClient with the standard resilience handler
// (retry, circuit breaker, timeouts) and StatsHandler inside it, so every attempt is timed.
AddSource<OpenMeteoSource>(OpenMeteoSource.SourceName);
AddSource<GitHubSource>(GitHubSource.SourceName, c =>
{
    c.DefaultRequestHeaders.UserAgent.ParseAdd("ApiAggregator/1.0");
    c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    var token = builder.Configuration["GitHub:Token"]; // optional, raises the rate limit
    if (!string.IsNullOrEmpty(token)) c.DefaultRequestHeaders.Authorization = new("Bearer", token);
});
AddSource<HackerNewsSource>(HackerNewsSource.SourceName);

void AddSource<T>(string name, Action<HttpClient>? configure = null) where T : class, IExternalApiSource
{
    var client = builder.Services.AddHttpClient<T>(c => { c.Timeout = TimeSpan.FromSeconds(30); configure?.Invoke(c); });
    client.AddStandardResilienceHandler();
    client.AddHttpMessageHandler(sp => new StatsHandler(name, sp.GetRequiredService<ApiStatsStore>()));
    builder.Services.AddTransient<IExternalApiSource>(sp => sp.GetRequiredService<T>());
}

// JWT authentication
var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
if (jwt.Key.Length < 32) throw new InvalidOperationException("Jwt:Key must be at least 32 characters.");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = jwt.Issuer, ValidAudience = jwt.Audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
        ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ValidateIssuerSigningKey = true,
    });
builder.Services.AddAuthorization();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new OpenApiInfo { Title = "API Aggregator", Version = "v1" });
    o.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, $"{typeof(Program).Assembly.GetName().Name}.xml"));
    o.ParameterFilter<SwaggerParameterFilter>();
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT", In = ParameterLocation.Header });
    o.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = [],
    });
});

var app = builder.Build();
app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();

public partial class Program;
