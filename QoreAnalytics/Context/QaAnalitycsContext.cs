using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Enums;

namespace QoreAnalytics.Models;

public partial class QaAnalitycsContext : DbContext
{
	public QaAnalitycsContext()
	{
	}

	public QaAnalitycsContext(DbContextOptions<QaAnalitycsContext> options)
		: base(options)
	{
	}

	public virtual DbSet<TbAvaliacoesDod> TbAvaliacoesDods { get; set; } = null!;
	public virtual DbSet<TbCommitsGit> TbCommitsGits { get; set; } = null!;
	public virtual DbSet<TbExecucoesTeste> TbExecucoesTestes { get; set; } = null!;
	public virtual DbSet<TbLogsAutoCura> TbLogsAutoCuras { get; set; } = null!;
	public virtual DbSet<TbMapeamentosDependencium> TbMapeamentosDependencia { get; set; } = null!;
	public virtual DbSet<TbMidiasExecucao> TbMidiasExecucaos { get; set; } = null!;
	public virtual DbSet<TbPassosExecucao> TbPassosExecucaos { get; set; } = null!;
	public virtual DbSet<TbPassosTeste> TbPassosTestes { get; set; } = null!;
	public virtual DbSet<TbPerfi> TbPerfis { get; set; } = null!;
	public virtual DbSet<TbPlanosTeste> TbPlanosTestes { get; set; } = null!;
	public virtual DbSet<TbProjeto> TbProjetos { get; set; } = null!;
	public virtual DbSet<TbRepositoriosGit> TbRepositoriosGits { get; set; } = null!;
	public virtual DbSet<TbTokensAtualizacao> TbTokensAtualizacaos { get; set; } = null!;
	public virtual DbSet<TbUsuario> TbUsuarios { get; set; } = null!;

	protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
	{
		// Se já estiver configurado via injeção de dependência no Program.cs, não sobrescreve
		if (!optionsBuilder.IsConfigured)
		{
			// Fallback apenas se instanciado sem DI
		}
	}

	protected override void OnModelCreating(ModelBuilder modelBuilder)
	{
		// 1. Mapeamento dos tipos ENUM vinculados aos enums tipados em C#
		modelBuilder.HasPostgresEnum<TpCamadaArquitetural>("public", "tp_camada_arquitetural");
		modelBuilder.HasPostgresEnum<TpDecisaoDod>("public", "tp_decisao_dod");
		modelBuilder.HasPostgresEnum<TpPerfilUsuario>("public", "tp_perfil_usuario");
		modelBuilder.HasPostgresEnum<TpStatusDod>("public", "tp_status_dod");
		modelBuilder.HasPostgresEnum<TpStatusExecucao>("public", "tp_status_execucao");
		modelBuilder.HasPostgresEnum<TpStatusHomologacaoCura>("public", "tp_status_homologacao_cura");
		modelBuilder.HasPostgresEnum<TpStatusPasso>("public", "tp_status_passo");
		modelBuilder.HasPostgresEnum<TpTipoAlteracaoGit>("public", "tp_tipo_alteracao_git");
		modelBuilder.HasPostgresEnum<TpTipoMidia>("public", "tp_tipo_midia");
		modelBuilder.HasPostgresEnum<TpTipoTeste>("public", "tp_tipo_teste");
		modelBuilder.HasPostgresExtension("pgcrypto");

		// 2. Mapeamento das tabelas
		modelBuilder.Entity<TbAvaliacoesDod>(entity =>
		{
			entity.HasKey(e => e.Id).HasName("pk_avaliacoes_dod");
			entity.ToTable("tb_avaliacoes_dod");

			entity.HasIndex(e => e.AvaliadoPorUsuarioId, "idx_avaliacoes_dod_avaliador_id");
			entity.HasIndex(e => e.ExecucaoTesteId, "idx_avaliacoes_dod_execucao_id");

			entity.Property(e => e.Id)
				.UseIdentityAlwaysColumn()
				.HasColumnName("id");
			entity.Property(e => e.AssinadoEm)
				.HasDefaultValueSql("now()")
				.HasColumnName("assinado_em");
			entity.Property(e => e.AvaliadoPorUsuarioId).HasColumnName("avaliado_por_usuario_id");
			entity.Property(e => e.ExecucaoTesteId).HasColumnName("execucao_teste_id");
			entity.Property(e => e.HashAssinatura).HasColumnName("hash_assinatura");
			entity.Property(e => e.JustificativaTecnica).HasColumnName("justificativa_tecnica");
			entity.Property(e => e.DecisaoParecer).HasColumnName("decisao_parecer");

			entity.HasOne(d => d.AvaliadoPorUsuario).WithMany(p => p.TbAvaliacoesDods)
				.HasForeignKey(d => d.AvaliadoPorUsuarioId)
				.OnDelete(DeleteBehavior.Restrict)
				.HasConstraintName("fk_avaliacoes_dod_avaliador");

			entity.HasOne(d => d.ExecucaoTeste).WithMany(p => p.TbAvaliacoesDods)
				.HasForeignKey(d => d.ExecucaoTesteId)
				.HasConstraintName("fk_avaliacoes_dod_execucao");
		});

		modelBuilder.Entity<TbCommitsGit>(entity =>
		{
			entity.HasKey(e => e.Id).HasName("pk_commits_git");
			entity.ToTable("tb_commits_git");

			entity.HasIndex(e => e.HashCommit, "idx_commits_git_hash");
			entity.HasIndex(e => new { e.RepositorioId, e.DataCommit }, "idx_commits_git_repositorio_data").IsDescending(false, true);

			entity.Property(e => e.Id)
				.UseIdentityAlwaysColumn()
				.HasColumnName("id");
			entity.Property(e => e.DataCommit)
				.HasDefaultValueSql("now()")
				.HasColumnName("data_commit");
			entity.Property(e => e.HashCommit).HasColumnName("hash_commit");
			entity.Property(e => e.Mensagem).HasColumnName("mensagem");
			entity.Property(e => e.NomeAutor).HasColumnName("nome_autor");
			entity.Property(e => e.NomeBranch).HasColumnName("nome_branch");
			entity.Property(e => e.RepositorioId).HasColumnName("repositorio_id");

			entity.HasOne(d => d.Repositorio).WithMany(p => p.TbCommitsGits)
				.HasForeignKey(d => d.RepositorioId)
				.HasConstraintName("fk_commits_git_repositorio");
		});

		modelBuilder.Entity<TbExecucoesTeste>(entity =>
		{
			entity.HasKey(e => e.Id).HasName("pk_execucoes_teste");

			entity.ToTable("tb_execucoes_teste")
				.HasAnnotation("Npgsql:StorageParameter:fillfactor", "85");

			entity.HasIndex(e => e.CommitGitId, "idx_execucoes_teste_commit_id");
			entity.HasIndex(e => e.PlanoTesteId, "idx_execucoes_teste_plano_id");
			entity.HasIndex(e => new { e.PlanoTesteId, e.StatusExecucao }, "idx_execucoes_teste_dashboard");

			entity.Property(e => e.Id)
				.UseIdentityAlwaysColumn()
				.HasColumnName("id");
			entity.Property(e => e.CommitGitId).HasColumnName("commit_git_id");
			entity.Property(e => e.FinalizadoEm).HasColumnName("finalizado_em");
			entity.Property(e => e.IniciadoEm)
				.HasDefaultValueSql("now()")
				.HasColumnName("iniciado_em");
			entity.Property(e => e.LogsBrutos).HasColumnName("logs_brutos");
			entity.Property(e => e.PassosAprovados).HasColumnName("passos_aprovados");
			entity.Property(e => e.PassosAutoCurados).HasColumnName("passos_auto_curados");
			entity.Property(e => e.PassosFalhos).HasColumnName("passos_falhos");
			entity.Property(e => e.PassosIgnorados).HasColumnName("passos_ignorados");
			entity.Property(e => e.PlanoTesteId).HasColumnName("plano_teste_id");
			entity.Property(e => e.StatusExecucao).HasColumnName("status_execucao");
			entity.Property(e => e.StatusDod).HasColumnName("status_dod");
			entity.Property(e => e.TotalPassos)
				.HasComputedColumnSql("(((passos_aprovados + passos_falhos) + passos_auto_curados) + passos_ignorados)", true)
				.HasColumnName("total_passos");

			entity.HasOne(d => d.CommitGit).WithMany(p => p.TbExecucoesTestes)
				.HasForeignKey(d => d.CommitGitId)
				.OnDelete(DeleteBehavior.SetNull)
				.HasConstraintName("fk_execucoes_teste_commit");

			entity.HasOne(d => d.PlanoTeste).WithMany(p => p.TbExecucoesTestes)
				.HasForeignKey(d => d.PlanoTesteId)
				.OnDelete(DeleteBehavior.SetNull)
				.HasConstraintName("fk_execucoes_teste_plano");
		});

		modelBuilder.Entity<TbLogsAutoCura>(entity =>
		{
			entity.HasKey(e => e.Id).HasName("pk_logs_auto_cura");
			entity.ToTable("tb_logs_auto_cura");

			entity.HasIndex(e => e.CriadoEm, "idx_logs_auto_cura_fila_pendente")
				.IsDescending()
				.HasFilter("(status_homologacao = 'PENDENTE_REVISAO'::tp_status_homologacao_cura)");

			entity.HasIndex(e => e.PassoExecucaoId, "idx_logs_auto_cura_passo_exec_id");
			entity.HasIndex(e => e.RevisadoPorUsuarioId, "idx_logs_auto_cura_revisor_id");

			entity.Property(e => e.Id)
				.UseIdentityAlwaysColumn()
				.HasColumnName("id");
			entity.Property(e => e.CriadoEm)
				.HasDefaultValueSql("now()")
				.HasColumnName("criado_em");
			entity.Property(e => e.JustificativaRevisao).HasColumnName("justificativa_revisao");
			entity.Property(e => e.PassoExecucaoId).HasColumnName("passo_execucao_id");
			entity.Property(e => e.PontuacaoConfianca)
				.HasPrecision(4, 3)
				.HasColumnName("pontuacao_confianca");
			entity.Property(e => e.RevisadoPorUsuarioId).HasColumnName("revisado_por_usuario_id");
			entity.Property(e => e.SeletorCurado).HasColumnName("seletor_curado");
			entity.Property(e => e.SeletorOriginal).HasColumnName("seletor_original");
			entity.Property(e => e.StatusHomologacao).HasColumnName("status_homologacao");

			entity.HasOne(d => d.PassoExecucao).WithMany(p => p.TbLogsAutoCuras)
				.HasForeignKey(d => d.PassoExecucaoId)
				.HasConstraintName("fk_logs_auto_cura_passo_exec");

			entity.HasOne(d => d.RevisadoPorUsuario).WithMany(p => p.TbLogsAutoCuras)
				.HasForeignKey(d => d.RevisadoPorUsuarioId)
				.OnDelete(DeleteBehavior.SetNull)
				.HasConstraintName("fk_logs_auto_cura_revisor");
		});

		modelBuilder.Entity<TbMapeamentosDependencium>(entity =>
		{
			entity.HasKey(e => e.Id).HasName("pk_mapeamentos_dependencia");
			entity.ToTable("tb_mapeamentos_dependencia");

			entity.HasIndex(e => e.PlanoTesteId, "idx_mapeamentos_dep_plano_teste_id");
			entity.HasIndex(e => new { e.ProjetoId, e.TipoCamada }, "idx_mapeamentos_dep_projeto_camada");

			entity.Property(e => e.Id)
				.UseIdentityAlwaysColumn()
				.HasColumnName("id");
			entity.Property(e => e.PadraoArquivoOrigem).HasColumnName("padrao_arquivo_origem");
			entity.Property(e => e.PlanoTesteId).HasColumnName("plano_teste_id");
			entity.Property(e => e.ProjetoId).HasColumnName("projeto_id");
			entity.Property(e => e.TipoCamada).HasColumnName("tipo_camada");

			entity.HasOne(d => d.PlanoTeste).WithMany(p => p.TbMapeamentosDependencia)
				.HasForeignKey(d => d.PlanoTesteId)
				.HasConstraintName("fk_mapeamentos_dep_plano_teste");

			entity.HasOne(d => d.Projeto).WithMany(p => p.TbMapeamentosDependencia)
				.HasForeignKey(d => d.ProjetoId)
				.HasConstraintName("fk_mapeamentos_dep_projeto");
		});

		modelBuilder.Entity<TbMidiasExecucao>(entity =>
		{
			entity.HasKey(e => e.Id).HasName("pk_midias_execucao");
			entity.ToTable("tb_midias_execucao");

			entity.HasIndex(e => e.ExecucaoTesteId, "idx_midias_execucao_teste_id");
			entity.HasIndex(e => e.ExpiraEm, "idx_midias_pendentes_expurgo").HasFilter("(esta_expurgado = false)");

			entity.Property(e => e.Id)
				.UseIdentityAlwaysColumn()
				.HasColumnName("id");
			entity.Property(e => e.CaminhoArmazenamento).HasColumnName("caminho_armazenamento");
			entity.Property(e => e.EstaExpurgado).HasColumnName("esta_expurgado");
			entity.Property(e => e.ExecucaoTesteId).HasColumnName("execucao_teste_id");
			entity.Property(e => e.ExpiraEm).HasColumnName("expira_em");
			entity.Property(e => e.TamanhoBytes).HasColumnName("tamanho_bytes");
			entity.Property(e => e.TipoMidia).HasColumnName("tipo_midia");

			entity.HasOne(d => d.ExecucaoTeste).WithMany(p => p.TbMidiasExecucaos)
				.HasForeignKey(d => d.ExecucaoTesteId)
				.HasConstraintName("fk_midias_execucao_teste");
		});

		modelBuilder.Entity<TbPassosExecucao>(entity =>
		{
			entity.HasKey(e => e.Id).HasName("pk_passos_execucao");

			entity.ToTable("tb_passos_execucao")
				.HasAnnotation("Npgsql:StorageParameter:fillfactor", "85");

			entity.HasIndex(e => e.PassoTesteId, "idx_passos_execucao_passo_teste_id");
			entity.HasIndex(e => new { e.ExecucaoTesteId, e.StatusPasso }, "idx_passos_execucao_sync_rca");

			entity.Property(e => e.Id)
				.UseIdentityAlwaysColumn()
				.HasColumnName("id");
			entity.Property(e => e.CaminhoCapturaTela).HasColumnName("caminho_captura_tela");
			entity.Property(e => e.DetalhesErro).HasColumnName("detalhes_erro");
			entity.Property(e => e.DuracaoMs).HasColumnName("duracao_ms");
			entity.Property(e => e.ExecucaoTesteId).HasColumnName("execucao_teste_id");
			entity.Property(e => e.NumeroPasso).HasColumnName("numero_passo");
			entity.Property(e => e.PassoTesteId).HasColumnName("passo_teste_id");
			entity.Property(e => e.TimestampRelativoMs).HasColumnName("timestamp_relativo_ms");
			entity.Property(e => e.StatusPasso).HasColumnName("status_passo");

			entity.HasOne(d => d.ExecucaoTeste).WithMany(p => p.TbPassosExecucaos)
				.HasForeignKey(d => d.ExecucaoTesteId)
				.HasConstraintName("fk_passos_execucao_execucao");

			entity.HasOne(d => d.PassoTeste).WithMany(p => p.TbPassosExecucaos)
				.HasForeignKey(d => d.PassoTesteId)
				.OnDelete(DeleteBehavior.SetNull)
				.HasConstraintName("fk_passos_execucao_passo");
		});

		modelBuilder.Entity<TbPassosTeste>(entity =>
		{
			entity.HasKey(e => e.Id).HasName("pk_passos_teste");
			entity.ToTable("tb_passos_teste");

			entity.HasIndex(e => new { e.PlanoTesteId, e.NumeroPasso }, "uq_passos_teste_ordem").IsUnique();

			entity.Property(e => e.Id)
				.UseIdentityAlwaysColumn()
				.HasColumnName("id");
			entity.Property(e => e.AcaoExecucao).HasColumnName("acao_execucao");
			entity.Property(e => e.CodigoIdentificador).HasColumnName("codigo_identificador");
			entity.Property(e => e.EhCriterioCriticoDod)
				.HasDefaultValue(true)
				.HasColumnName("eh_criterio_critico_dod");
			entity.Property(e => e.EhSeletorEstrito).HasColumnName("eh_seletor_estrito");
			entity.Property(e => e.NumeroPasso).HasColumnName("numero_passo");
			entity.Property(e => e.PlanoTesteId).HasColumnName("plano_teste_id");
			entity.Property(e => e.ResultadoEsperado).HasColumnName("resultado_esperado");
			entity.Property(e => e.TituloPasso).HasColumnName("titulo_passo");
			entity.Property(e => e.TipoTeste).HasColumnName("tipo_teste");

			entity.HasOne(d => d.PlanoTeste).WithMany(p => p.TbPassosTestes)
				.HasForeignKey(d => d.PlanoTesteId)
				.HasConstraintName("fk_passos_teste_plano");
		});

		modelBuilder.Entity<TbPerfi>(entity =>
		{
			entity.HasKey(e => e.Id).HasName("pk_perfis");
			entity.ToTable("tb_perfis");

			entity.HasIndex(e => e.Nome, "uq_perfis_nome").IsUnique();

			entity.Property(e => e.Id)
				.UseIdentityAlwaysColumn()
				.HasColumnName("id");
			entity.Property(e => e.Nome).HasColumnName("nome");
			entity.Property(e => e.Descricao).HasColumnName("descricao");
		});

		modelBuilder.Entity<TbPlanosTeste>(entity =>
		{
			entity.HasKey(e => e.Id).HasName("pk_planos_teste");
			entity.ToTable("tb_planos_teste");

			entity.HasIndex(e => e.ProjetoId, "idx_planos_teste_projeto_id");

			entity.Property(e => e.Id)
				.UseIdentityAlwaysColumn()
				.HasColumnName("id");
			entity.Property(e => e.CriadoEm)
				.HasDefaultValueSql("now()")
				.HasColumnName("criado_em");
			entity.Property(e => e.ModeloIaUtilizado).HasColumnName("modelo_ia_utilizado");
			entity.Property(e => e.ProjetoId).HasColumnName("projeto_id");
			entity.Property(e => e.PromptOrigem).HasColumnName("prompt_origem");
			entity.Property(e => e.Titulo).HasColumnName("titulo");
			entity.Property(e => e.UrlAlvo).HasColumnName("url_alvo");

			entity.HasOne(d => d.Projeto).WithMany(p => p.TbPlanosTestes)
				.HasForeignKey(d => d.ProjetoId)
				.HasConstraintName("fk_planos_teste_projeto");
		});

		modelBuilder.Entity<TbProjeto>(entity =>
		{
			entity.HasKey(e => e.Id).HasName("pk_projetos");
			entity.ToTable("tb_projetos");

			entity.Property(e => e.Id)
				.UseIdentityAlwaysColumn()
				.HasColumnName("id");
			entity.Property(e => e.CriadoEm)
				.HasDefaultValueSql("now()")
				.HasColumnName("criado_em");
			entity.Property(e => e.Nome).HasColumnName("nome");
			entity.Property(e => e.UrlAlvo).HasColumnName("url_alvo");
			entity.Property(e => e.UrlSwagger).HasColumnName("url_swagger");

			entity.HasMany(d => d.Usuarios).WithMany(p => p.Projetos)
				.UsingEntity<Dictionary<string, object>>(
					"tb_projetos_usuarios",
					r => r.HasOne<TbUsuario>().WithMany().HasForeignKey("usuario_id").HasConstraintName("fk_projetos_usuarios_usuario"),
					l => l.HasOne<TbProjeto>().WithMany().HasForeignKey("projeto_id").HasConstraintName("fk_projetos_usuarios_projeto"),
					j =>
					{
						j.HasKey("projeto_id", "usuario_id").HasName("pk_projetos_usuarios");
						j.ToTable("tb_projetos_usuarios");
						j.HasIndex(new[] { "usuario_id" }, "idx_projetos_usuarios_usuario_id");
						j.IndexerProperty<DateTime>("atribuido_em").HasDefaultValueSql("now()").HasColumnName("atribuido_em");
						j.IndexerProperty<int>("projeto_id").HasColumnName("projeto_id");
						j.IndexerProperty<Guid>("usuario_id").HasColumnName("usuario_id");
					});
		});

		modelBuilder.Entity<TbRepositoriosGit>(entity =>
		{
			entity.HasKey(e => e.Id).HasName("pk_repositorios_git");
			entity.ToTable("tb_repositorios_git");

			entity.HasIndex(e => e.ProjetoId, "idx_repositorios_git_projeto_id");

			entity.Property(e => e.Id)
				.UseIdentityAlwaysColumn()
				.HasColumnName("id");
			entity.Property(e => e.BranchPadrao)
				.HasDefaultValueSql("'main'::text")
				.HasColumnName("branch_padrao");
			entity.Property(e => e.EstaAtivo)
				.HasDefaultValue(true)
				.HasColumnName("esta_ativo");
			entity.Property(e => e.ProjetoId).HasColumnName("projeto_id");
			entity.Property(e => e.SegredoWebhookCriptografado).HasColumnName("segredo_webhook_criptografado");
			entity.Property(e => e.UrlRepositorio).HasColumnName("url_repositorio");

			entity.HasOne(d => d.Projeto).WithMany(p => p.TbRepositoriosGits)
				.HasForeignKey(d => d.ProjetoId)
				.HasConstraintName("fk_repositorios_git_projeto");
		});

		modelBuilder.Entity<TbTokensAtualizacao>(entity =>
		{
			entity.HasKey(e => e.Id).HasName("pk_tokens_atualizacao");

			entity.ToTable("tb_tokens_atualizacao")
				.HasAnnotation("Npgsql:StorageParameter:fillfactor", "85");

			entity.HasIndex(e => new { e.UsuarioId, e.ExpiraEm }, "idx_tokens_atualizacao_usuario_ativos").HasFilter("(esta_revogado = false)");
			entity.HasIndex(e => e.HashToken, "uq_tokens_atualizacao_hash").IsUnique();

			entity.Property(e => e.Id)
				.HasDefaultValueSql("gen_random_uuid()")
				.HasColumnName("id");
			entity.Property(e => e.EstaRevogado).HasColumnName("esta_revogado");
			entity.Property(e => e.ExpiraEm).HasColumnName("expira_em");
			entity.Property(e => e.HashToken).HasColumnName("hash_token");
			entity.Property(e => e.SubstituidoEm).HasColumnName("substituido_em");
			entity.Property(e => e.UsuarioId).HasColumnName("usuario_id");

			entity.HasOne(d => d.Usuario).WithMany(p => p.TbTokensAtualizacaos)
				.HasForeignKey(d => d.UsuarioId)
				.HasConstraintName("fk_tokens_atualizacao_usuario");
		});

		modelBuilder.Entity<TbUsuario>(entity =>
		{
			entity.HasKey(e => e.Id).HasName("pk_usuarios");

			entity.ToTable("tb_usuarios")
				.HasAnnotation("Npgsql:StorageParameter:fillfactor", "90");

			entity.HasIndex(e => e.Email, "uq_usuarios_email").IsUnique();

			entity.Property(e => e.Id)
				.HasDefaultValueSql("gen_random_uuid()")
				.HasColumnName("id");
			entity.Property(e => e.CriadoEm)
				.HasDefaultValueSql("now()")
				.HasColumnName("criado_em");
			entity.Property(e => e.Email).HasColumnName("email");
			entity.Property(e => e.EstaAtivo)
				.HasDefaultValue(true)
				.HasColumnName("esta_ativo");
			entity.Property(e => e.HashSenha).HasColumnName("hash_senha");
			entity.Property(e => e.Nome).HasColumnName("nome");
			entity.HasIndex(e => e.PerfilId, "idx_usuarios_perfil_id");

			entity.Property(e => e.PerfilId)
				.HasDefaultValue((short)1)
				.HasColumnName("perfil_id");

			entity.HasOne(d => d.Perfil).WithMany(p => p.TbUsuarios)
				.HasForeignKey(d => d.PerfilId)
				.OnDelete(DeleteBehavior.Restrict)
				.HasConstraintName("fk_usuarios_perfil");
		});


		OnModelCreatingPartial(modelBuilder);
	}

	partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
