using Microsoft.EntityFrameworkCore;
using Npgsql;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using QoreAnalytics.Repositories;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
dataSourceBuilder.MapearEnumsPostgres();
var dataSource = dataSourceBuilder.Build();

builder.Services.AddDbContext<QaAnalitycsContext>(options =>
    options.UseNpgsql(dataSource, o => o.MapearEnumsPostgres()));

// Projetos
builder.Services.AddScoped<IProjetoRepository, ProjetoRepository>();
builder.Services.AddScoped<ProjetoService>();

//PlanosTeste
builder.Services.AddScoped<IPlanosTesteRepository, PlanosTesteRepository>();
builder.Services.AddScoped<PlanosTesteService>();

// Usuários & Autenticação
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<UserService>();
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

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseCors("CorsPolicy");

app.UseAuthorization();

app.MapControllers();

app.Run();
