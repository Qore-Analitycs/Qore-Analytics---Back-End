using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Npgsql;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.Applications.Configurations;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.Context;
using QoreAnalytics.Enums;
using QoreAnalytics.Extensions;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using QoreAnalytics.Repositories;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Cole apenas o token JWT (sem a palavra Bearer)."
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

var connectionStringBuilder = new NpgsqlConnectionStringBuilder(
    builder.Configuration.GetConnectionString("DefaultConnection"))
{
    KeepAlive = 20,
    TcpKeepAlive = true,
    ConnectionIdleLifetime = 30,
    ConnectionPruningInterval = 10,
    Timeout = 15,
    CommandTimeout = 30
};
var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionStringBuilder.ConnectionString);
dataSourceBuilder.MapearEnumsPostgres();
var dataSource = dataSourceBuilder.Build();

builder.Services.AddDbContext<QaAnalitycsContext>(options =>
    options.UseNpgsql(dataSource, o =>
    {
        o.MapearEnumsPostgres();
        o.EnableRetryOnFailure(
            maxRetryCount: 3,
            maxRetryDelay: TimeSpan.FromSeconds(2),
            errorCodesToAdd: null);
    }));

// Projetos
builder.Services.AddScoped<IProjetoRepository, ProjetoRepository>();
builder.Services.AddScoped<ProjetoService>();

// Gemini (compartilhado para geração de plano e agente Playwright)
builder.Services.Configure<GeminiSettings>(
    builder.Configuration.GetSection("Gemini")
);
builder.Services.AddHttpClient<GeminiClientService>(client =>
{
    client.BaseAddress = new Uri("https://generativelanguage.googleapis.com/v1beta/");
    client.Timeout = TimeSpan.FromSeconds(60);
});

// PassosTeste, GitHub Diff & Geração IA
builder.Services.AddHttpClient<IGitHubDiffPort, GitHubRestAdapter>(client =>
{
    client.BaseAddress = new Uri("https://api.github.com/");
    client.Timeout = TimeSpan.FromSeconds(20);
});
builder.Services.AddScoped<IPassosTesteRepository, PassosTesteRepository>();
builder.Services.AddScoped<PassosTesteService>();
builder.Services.AddScoped<IGeradorPlanoTeste>(sp => sp.GetRequiredService<PassosTesteService>());

// Playwright MCP & Orquestração de Execuções
builder.Services.Configure<PlaywrightMcpSettings>(
    builder.Configuration.GetSection("PlaywrightMcp"));
builder.Services.AddSingleton<ExecucaoAoVivoStore>();
builder.Services.AddSingleton<EnumService>();
builder.Services.AddScoped<PlaywrightService>();
builder.Services.AddScoped<PlaywrightAgenteService>();
builder.Services.AddScoped<IExecutorPlaywright>(sp => sp.GetRequiredService<PlaywrightAgenteService>());
builder.Services.AddScoped<IExecucaoRepositorio, ExecucaoRepositorio>();
builder.Services.AddScoped<ExecucaoOrquestradorService>();
builder.Services.AddHostedService<RecuperacaoExecucoesStartupService>();

// Usuários & Autenticação
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<ArmazenamentoImagemService>();

builder.Services.AddScoped<IRepositorioRepository, RepositorioRepository>();
builder.Services.AddScoped<RepositorioService>();

builder.Services.AddScoped<GeradorTokenJwt>();
builder.Services.AddScoped<AutenticacaoService>();

// CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("CorsPolicy", policy =>
    {
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
    });
});

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!)),
            ClockSkew = TimeSpan.Zero
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    app.MapOpenApi();   
}

//app.UseHttpsRedirection();

var pastaEvidencias = Path.Combine(builder.Environment.ContentRootPath, "wwwroot", "evidencias");
Directory.CreateDirectory(pastaEvidencias);

var contentTypeProvider = new FileExtensionContentTypeProvider();
contentTypeProvider.Mappings[".webm"] = "video/webm";
contentTypeProvider.Mappings[".png"] = "image/png";

app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = contentTypeProvider,
    OnPrepareResponse = ctx =>
    {
        if (ctx.File.Name.StartsWith("live", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate, max-age=0";
        }
    }
});

var pastaUploads = Path.Combine(builder.Environment.ContentRootPath, "uploads");
Directory.CreateDirectory(pastaUploads);

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(pastaUploads),
    RequestPath = "/uploads"
});

app.UseCors("CorsPolicy");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
