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
using QoreAnalytics.Middleware;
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
    CommandTimeout = 60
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

// Projetos & Empresas
builder.Services.AddScoped<IEmpresaRepository, EmpresaRepository>();
builder.Services.AddScoped<EmpresaService>();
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

// Cache distribuído Redis (resiliente com circuit breaker e fallback em memória)
builder.Services.AddMemoryCache();
builder.Services.Configure<RedisSettings>(options =>
{
    builder.Configuration.GetSection("Redis").Bind(options);
    var resolvedConn = RedisSettings.ResolverConnectionString(builder.Configuration);
    if (!string.IsNullOrWhiteSpace(resolvedConn))
    {
        options.ConnectionString = resolvedConn;
    }
});
builder.Services.AddSingleton<IAppCacheService>(sp =>
{
    var settings = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<RedisSettings>>().Value;
    var memoryCache = sp.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>();
    var cacheLogger = sp.GetRequiredService<ILogger<ResilientRedisCacheService>>();
    var setupLogger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("RedisSetup");

    StackExchange.Redis.IConnectionMultiplexer? mux = null;
    var options = RedisSettings.CriarConfigurationOptions(settings);
    if (options == null)
    {
        setupLogger.LogInformation("Redis não configurado ou desabilitado; utilizando fallback em memória.");
    }
    else
    {
        try
        {
            mux = StackExchange.Redis.ConnectionMultiplexer.Connect(options);
        }
        catch (Exception ex)
        {
            setupLogger.LogWarning("Falha inicial ao conectar no Redis ({Mensagem}); fallback em memória permanecerá ativo até reconexão.", ex.Message);
        }
    }

    return new ResilientRedisCacheService(
        sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<RedisSettings>>(),
        memoryCache,
        cacheLogger,
        mux);
});

// Playwright MCP & Orquestração de Execuções
builder.Services.Configure<PlaywrightMcpSettings>(
    builder.Configuration.GetSection("PlaywrightMcp"));
builder.Services.AddSingleton<ExecucaoAoVivoStore>();
builder.Services.AddScoped<EnumService>();
builder.Services.AddScoped<PlaywrightService>();
builder.Services.AddScoped<PlaywrightAgenteService>();
builder.Services.AddScoped<IExecutorPlaywright>(sp => sp.GetRequiredService<PlaywrightAgenteService>());
builder.Services.AddScoped<IExecucaoRepositorio, ExecucaoRepositorio>();
builder.Services.AddScoped<ExecucaoOrquestradorService>();
builder.Services.AddScoped<IDashboardRepository, DashboardRepository>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<IProjetoAcessoService, ProjetoAcessoService>();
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
    app.MapGet("/swagger-media.js", () => Results.Content("""
        (function () {
          var blobCache = new WeakMap();
          function getBlobUrl(blob) {
            if (!blobCache.has(blob)) blobCache.set(blob, window.URL.createObjectURL(blob));
            return blobCache.get(blob);
          }
          function wrapSwagger() {
            var orig = window.SwaggerUIBundle;
            if (!orig || orig.__qoreWrapped) return;
            var mediaPlugin = function (system) {
              var R = (system && system.React) || window.React;
              return {
                wrapComponents: {
                  responseBody: function (Original, sys) {
                    var ReactRef = (sys && sys.React) || R || window.React;
                    return function QoreResponseBody(props) {
                      var ct = (props && props.contentType) || '';
                      var headers = (props && props.headers) || {};
                      var disp = headers['content-disposition'] || headers['Content-Disposition'] || '';
                      var isAttachment = /attachment/i.test(disp);

                      if (/^video\//i.test(ct) && !isAttachment && props.content instanceof Blob && props.content.size > 0 && ReactRef) {
                        var url = getBlobUrl(props.content);
                        return ReactRef.createElement('div', null,
                          ReactRef.createElement('h5', null, 'Response body'),
                          ReactRef.createElement('video', {
                            key: url,
                            controls: true,
                            preload: 'metadata',
                            src: url,
                            style: { width: '100%', maxHeight: '420px', borderRadius: '8px', background: '#0f172a', display: 'block' }
                          }),
                          ReactRef.createElement('div', { style: { marginTop: '8px' } },
                            ReactRef.createElement('a', {
                              href: url,
                              download: 'execucao.webm',
                              style: { display: 'inline-block', padding: '6px 12px', background: '#4990e2', color: '#fff', borderRadius: '4px', textDecoration: 'none', fontWeight: 600, fontSize: '12px' }
                            }, 'Download vídeo (.webm)')
                          )
                        );
                      }

                      if (/^text\/html/i.test(ct) && !isAttachment && props.url && ReactRef) {
                        return ReactRef.createElement('div', null,
                          ReactRef.createElement('div', { style: { marginBottom: '8px' } },
                            ReactRef.createElement('a', {
                              href: props.url,
                              target: '_blank',
                              rel: 'noopener noreferrer',
                              style: { display: 'inline-block', padding: '6px 12px', background: '#f97316', color: '#fff', borderRadius: '4px', textDecoration: 'none', fontWeight: 600, fontSize: '12px', marginRight: '8px' }
                            }, 'Abrir relatório em nova aba')
                          ),
                          ReactRef.createElement(Original, props)
                        );
                      }

                      return ReactRef ? ReactRef.createElement(Original, props) : null;
                    };
                  }
                }
              };
            };
            var wrapped = function (cfg) {
              cfg = cfg || {};
              cfg.plugins = (cfg.plugins || []).concat([mediaPlugin]);
              return orig(cfg);
            };
            Object.keys(orig).forEach(function (k) { wrapped[k] = orig[k]; });
            wrapped.__qoreWrapped = true;
            window.SwaggerUIBundle = wrapped;
          }
          if (document.readyState === 'loading') {
            document.addEventListener('DOMContentLoaded', wrapSwagger);
          } else {
            wrapSwagger();
          }
        })();
        """, "application/javascript; charset=utf-8"))
        .ExcludeFromDescription();

    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.InjectJavascript("/swagger-media.js");
    });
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
app.UseMiddleware<AutorizacaoRbacMiddleware>();

app.MapControllers();

app.Run();
