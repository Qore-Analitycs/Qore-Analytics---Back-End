using Microsoft.EntityFrameworkCore;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;
using Npgsql.NameTranslation;
using QoreAnalytics.Enums;

namespace QoreAnalytics.Models;

public static class PostgresEnumMappings
{
    // 1. Mapeamento no NpgsqlDataSourceBuilder (ADO.NET)
    private static readonly INpgsqlNameTranslator translator = new NpgsqlNullNameTranslator();
    public static NpgsqlDataSourceBuilder MapearEnumsPostgres(this NpgsqlDataSourceBuilder builder)
    {
        //var translator = new NpgsqlNullNameTranslator();

        builder.MapEnum<TpCamadaArquitetural>("tp_camada_arquitetural", translator);
        builder.MapEnum<TpDecisaoDod>("tp_decisao_dod", translator);
        builder.MapEnum<TpPerfilUsuario>("tp_perfil_usuario", translator);
        builder.MapEnum<TpStatusDod>("tp_status_dod", translator);
        builder.MapEnum<TpStatusExecucao>("tp_status_execucao", translator);
        builder.MapEnum<TpStatusHomologacaoCura>("tp_status_homologacao_cura", translator);
        builder.MapEnum<TpStatusPasso>("tp_status_passo", translator);
        builder.MapEnum<TpTipoAlteracaoGit>("tp_tipo_alteracao_git", translator);
        builder.MapEnum<TpTipoMidia>("tp_tipo_midia", translator);
        builder.MapEnum<TpTipoTeste>("tp_tipo_teste", translator);
        builder.MapEnum<TpEmpresa>("tp_empresa", translator);

        return builder;
    }

    // 2. Mapeamento no NpgsqlDbContextOptionsBuilder (EF Core TypeMappingSource)
    public static NpgsqlDbContextOptionsBuilder MapearEnumsPostgres(this NpgsqlDbContextOptionsBuilder builder)
    {
        //var translator = new NpgsqlNullNameTranslator();

        builder.MapEnum<TpCamadaArquitetural>("tp_camada_arquitetural", "public", translator);
        builder.MapEnum<TpDecisaoDod>("tp_decisao_dod", "public", translator);
        builder.MapEnum<TpPerfilUsuario>("tp_perfil_usuario", "public", translator);
        builder.MapEnum<TpStatusDod>("tp_status_dod", "public", translator);
        builder.MapEnum<TpStatusExecucao>("tp_status_execucao", "public", translator);
        builder.MapEnum<TpStatusHomologacaoCura>("tp_status_homologacao_cura", "public", translator);
        builder.MapEnum<TpStatusPasso>("tp_status_passo", "public", translator);
        builder.MapEnum<TpTipoAlteracaoGit>("tp_tipo_alteracao_git", "public", translator);
        builder.MapEnum<TpTipoMidia>("tp_tipo_midia", "public", translator);
        builder.MapEnum<TpTipoTeste>("tp_tipo_teste", "public", translator);
        builder.MapEnum<TpEmpresa>("tp_empresa", "public", translator);

        return builder;
    }

    // 3. Mapeamento no ModelBuilder (EF Core Metadata)
    public static void MapearEnumsPostgres(this ModelBuilder modelBuilder)
    {
        //var translator = new NpgsqlNullNameTranslator();

        modelBuilder.HasPostgresEnum<TpCamadaArquitetural>("public", "tp_camada_arquitetural", translator);
        modelBuilder.HasPostgresEnum<TpDecisaoDod>("public", "tp_decisao_dod", translator);
        modelBuilder.HasPostgresEnum<TpPerfilUsuario>("public", "tp_perfil_usuario", translator);
        modelBuilder.HasPostgresEnum<TpStatusDod>("public", "tp_status_dod", translator);
        modelBuilder.HasPostgresEnum<TpStatusExecucao>("public", "tp_status_execucao", translator);
        modelBuilder.HasPostgresEnum<TpStatusHomologacaoCura>("public", "tp_status_homologacao_cura", translator);
        modelBuilder.HasPostgresEnum<TpStatusPasso>("public", "tp_status_passo", translator);
        modelBuilder.HasPostgresEnum<TpTipoAlteracaoGit>("public", "tp_tipo_alteracao_git", translator);
        modelBuilder.HasPostgresEnum<TpTipoMidia>("public", "tp_tipo_midia", translator);
        modelBuilder.HasPostgresEnum<TpTipoTeste>("public", "tp_tipo_teste", translator);
        modelBuilder.HasPostgresEnum<TpEmpresa>("public", "tp_empresa", translator);
    }
}
