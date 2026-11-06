using Microsoft.EntityFrameworkCore;
using Npgsql;
using Npgsql.NameTranslation;
using QoreAnalytics.Context;
using QoreAnalytics.Enums;
using QoreAnalytics.Models;

namespace QoreAnalytics.Extensions;

public static class DatabaseExtensions
{
    public static IServiceCollection AddDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");

        var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
        dataSourceBuilder.MapEnum<TpPerfilUsuario>("tp_perfil_usuario", new NpgsqlNullNameTranslator());
        // um MapEnum por enum
        var dataSource = dataSourceBuilder.Build();

        services.AddDbContext<QaClaudeContext>(options =>
            options.UseNpgsql(dataSource, o => o.MapEnum<TpPerfilUsuario>("tp_perfil_usuario", nameTranslator: new NpgsqlNullNameTranslator())));

        return services;
    }
}