namespace QoreAnalytics.Repositories
{
    /// <summary>
    /// DDL idempotente para criação completa da estrutura base do banco PostgreSQL
    /// quando a aplicação inicia contra uma base vazia (ex.: novo Postgres no Easypanel).
    /// Nunca apaga ou sobrescreve dados existentes.
    /// </summary>
    internal static class BancoSchemaBootstrap
    {
        internal const string SqlSchemaBaseIdempotente = """
            DO $$
            BEGIN
                CREATE EXTENSION IF NOT EXISTS pgcrypto WITH SCHEMA public;
            EXCEPTION WHEN OTHERS THEN
                NULL;
            END $$;

            DO $$
            BEGIN
                IF to_regtype('public.tp_camada_arquitetural') IS NULL THEN
                    CREATE TYPE public.tp_camada_arquitetural AS ENUM ('FRONTEND', 'BACKEND', 'INFRA');
                END IF;
                IF to_regtype('public.tp_decisao_dod') IS NULL THEN
                    CREATE TYPE public.tp_decisao_dod AS ENUM ('APROVADO_POR_QA', 'REPROVADO_POR_QA');
                END IF;
                IF to_regtype('public.tp_perfil_usuario') IS NULL THEN
                    CREATE TYPE public.tp_perfil_usuario AS ENUM ('DEV', 'QA', 'ADMIN');
                END IF;
                IF to_regtype('public.tp_status_dod') IS NULL THEN
                    CREATE TYPE public.tp_status_dod AS ENUM ('PENDENTE', 'APROVADO', 'AVISO_DOD', 'IMPEDITIVO_BLOCKER', 'APROVADO_POR_QA', 'REPROVADO_POR_QA');
                END IF;
                IF to_regtype('public.tp_status_execucao') IS NULL THEN
                    CREATE TYPE public.tp_status_execucao AS ENUM ('PENDENTE', 'EXECUTANDO', 'APROVADO', 'FALHO', 'ABORTADO_TIMEOUT', 'ISENTO_NAO_CODIGO');
                END IF;
                IF to_regtype('public.tp_status_homologacao_cura') IS NULL THEN
                    CREATE TYPE public.tp_status_homologacao_cura AS ENUM ('PENDENTE_REVISAO', 'APROVADO', 'REJEITADO');
                END IF;
                IF to_regtype('public.tp_status_passo') IS NULL THEN
                    CREATE TYPE public.tp_status_passo AS ENUM ('PENDENTE', 'EXECUTANDO', 'APROVADO', 'FALHO', 'APROVADO_COM_CURA', 'IGNORADO');
                END IF;
                IF to_regtype('public.tp_tipo_alteracao_git') IS NULL THEN
                    CREATE TYPE public.tp_tipo_alteracao_git AS ENUM ('ADICIONADO', 'MODIFICADO', 'REMOVIDO', 'RENOMEADO');
                END IF;
                IF to_regtype('public.tp_tipo_midia') IS NULL THEN
                    CREATE TYPE public.tp_tipo_midia AS ENUM ('VIDEO_WEBM', 'RASTRO_PLAYWRIGHT', 'IMAGEM');
                END IF;
                IF to_regtype('public.tp_tipo_teste') IS NULL THEN
                    CREATE TYPE public.tp_tipo_teste AS ENUM ('FUNCIONAL', 'REGRESSAO', 'NEGATIVO', 'BORDA', 'SEGURANCA');
                END IF;
                IF to_regtype('public.tp_empresa') IS NULL THEN
                    CREATE TYPE public.tp_empresa AS ENUM ('ALFA_SOLUCOES', 'BETA_SISTEMAS', 'GAMA_TECNOLOGIA');
                END IF;
            END $$;

            CREATE TABLE IF NOT EXISTS public.tb_perfis (
                id smallint GENERATED ALWAYS AS IDENTITY (START WITH 1 INCREMENT BY 1),
                nome public.tp_perfil_usuario NOT NULL,
                descricao text NOT NULL,
                CONSTRAINT pk_perfis PRIMARY KEY (id),
                CONSTRAINT uq_perfis_nome UNIQUE (nome)
            );

            CREATE TABLE IF NOT EXISTS public.tb_usuarios (
                criado_em timestamp with time zone DEFAULT now() NOT NULL,
                id uuid DEFAULT gen_random_uuid() NOT NULL,
                esta_ativo boolean DEFAULT true NOT NULL,
                nome text NOT NULL,
                email text NOT NULL,
                hash_senha bytea NOT NULL,
                perfil_id smallint DEFAULT 1 NOT NULL,
                CONSTRAINT pk_usuarios PRIMARY KEY (id),
                CONSTRAINT uq_usuarios_email UNIQUE (email),
                CONSTRAINT ck_usuarios_email_minusculo CHECK ((email = lower(email)) AND (char_length(email) >= 5) AND (char_length(email) <= 150)),
                CONSTRAINT ck_usuarios_nome_tamanho CHECK ((char_length(TRIM(BOTH FROM nome)) >= 2) AND (char_length(TRIM(BOTH FROM nome)) <= 120))
            ) WITH (fillfactor='90');

            CREATE TABLE IF NOT EXISTS public.tb_projetos (
                criado_em timestamp with time zone DEFAULT now() NOT NULL,
                id integer GENERATED ALWAYS AS IDENTITY (START WITH 1 INCREMENT BY 1),
                nome text NOT NULL,
                url_alvo text NULL,
                url_swagger text NULL,
                CONSTRAINT pk_projetos PRIMARY KEY (id),
                CONSTRAINT ck_projetos_nome_tamanho CHECK ((char_length(TRIM(BOTH FROM nome)) >= 2) AND (char_length(TRIM(BOTH FROM nome)) <= 150)),
                CONSTRAINT ck_projetos_url_alvo_tamanho CHECK (url_alvo IS NULL OR char_length(url_alvo) <= 300)
            );

            CREATE TABLE IF NOT EXISTS public.tb_projetos_usuarios (
                atribuido_em timestamp with time zone DEFAULT now() NOT NULL,
                projeto_id integer NOT NULL,
                usuario_id uuid NOT NULL,
                CONSTRAINT pk_projetos_usuarios PRIMARY KEY (projeto_id, usuario_id)
            );

            CREATE TABLE IF NOT EXISTS public.tb_repositorios_git (
                id integer GENERATED ALWAYS AS IDENTITY (START WITH 1 INCREMENT BY 1),
                projeto_id integer NOT NULL,
                esta_ativo boolean DEFAULT true NOT NULL,
                url_repositorio text NOT NULL,
                segredo_webhook_criptografado text NOT NULL,
                branch_padrao text DEFAULT 'main'::text NOT NULL,
                CONSTRAINT pk_repositorios_git PRIMARY KEY (id),
                CONSTRAINT ck_repositorios_branch_tamanho CHECK (char_length(branch_padrao) <= 100),
                CONSTRAINT ck_repositorios_url_tamanho CHECK (char_length(url_repositorio) <= 255)
            );

            CREATE TABLE IF NOT EXISTS public.tb_commits_git (
                data_commit timestamp with time zone DEFAULT now() NOT NULL,
                id integer GENERATED ALWAYS AS IDENTITY (START WITH 1 INCREMENT BY 1),
                repositorio_id integer NOT NULL,
                hash_commit text NOT NULL,
                nome_branch text NOT NULL,
                nome_autor text NOT NULL,
                mensagem text NOT NULL,
                CONSTRAINT pk_commits_git PRIMARY KEY (id),
                CONSTRAINT ck_commits_git_hash_tamanho CHECK ((char_length(hash_commit) >= 7) AND (char_length(hash_commit) <= 64))
            );

            CREATE TABLE IF NOT EXISTS public.tb_planos_teste (
                criado_em timestamp with time zone DEFAULT now() NOT NULL,
                id integer GENERATED ALWAYS AS IDENTITY (START WITH 1 INCREMENT BY 1),
                projeto_id integer NOT NULL,
                titulo text NOT NULL,
                url_alvo text NOT NULL,
                modelo_ia_utilizado text NULL,
                prompt_origem text NULL,
                CONSTRAINT pk_planos_teste PRIMARY KEY (id),
                CONSTRAINT ck_planos_teste_titulo_tamanho CHECK ((char_length(TRIM(BOTH FROM titulo)) >= 3) AND (char_length(TRIM(BOTH FROM titulo)) <= 200))
            );

            CREATE TABLE IF NOT EXISTS public.tb_passos_teste (
                id integer GENERATED ALWAYS AS IDENTITY (START WITH 1 INCREMENT BY 1),
                plano_teste_id integer NOT NULL,
                tipo_teste public.tp_tipo_teste DEFAULT 'FUNCIONAL'::public.tp_tipo_teste NOT NULL,
                numero_passo smallint NOT NULL,
                eh_seletor_estrito boolean DEFAULT false NOT NULL,
                eh_criterio_critico_dod boolean DEFAULT true NOT NULL,
                codigo_identificador text NULL,
                titulo_passo text NOT NULL,
                acao_execucao text NOT NULL,
                resultado_esperado text NULL,
                CONSTRAINT pk_passos_teste PRIMARY KEY (id),
                CONSTRAINT uq_passos_teste_ordem UNIQUE (plano_teste_id, numero_passo),
                CONSTRAINT ck_passos_teste_numero_positivo CHECK (numero_passo > 0)
            );

            CREATE TABLE IF NOT EXISTS public.tb_execucoes_teste (
                iniciado_em timestamp with time zone DEFAULT now() NOT NULL,
                finalizado_em timestamp with time zone NULL,
                id integer GENERATED ALWAYS AS IDENTITY (START WITH 1 INCREMENT BY 1),
                plano_teste_id integer NULL,
                commit_git_id integer NULL,
                status_execucao public.tp_status_execucao DEFAULT 'PENDENTE'::public.tp_status_execucao NOT NULL,
                status_dod public.tp_status_dod DEFAULT 'PENDENTE'::public.tp_status_dod NOT NULL,
                passos_aprovados smallint DEFAULT 0 NOT NULL,
                passos_falhos smallint DEFAULT 0 NOT NULL,
                passos_auto_curados smallint DEFAULT 0 NOT NULL,
                passos_ignorados smallint DEFAULT 0 NOT NULL,
                total_passos smallint GENERATED ALWAYS AS (((passos_aprovados + passos_falhos) + passos_auto_curados) + passos_ignorados) STORED,
                logs_brutos text NULL,
                CONSTRAINT pk_execucoes_teste PRIMARY KEY (id),
                CONSTRAINT ck_execucoes_contadores_positivos CHECK ((passos_aprovados >= 0) AND (passos_falhos >= 0) AND (passos_auto_curados >= 0) AND (passos_ignorados >= 0))
            ) WITH (fillfactor='85');

            CREATE TABLE IF NOT EXISTS public.tb_passos_execucao (
                id integer GENERATED ALWAYS AS IDENTITY (START WITH 1 INCREMENT BY 1),
                execucao_teste_id integer NOT NULL,
                passo_teste_id integer NULL,
                duracao_ms integer DEFAULT 0 NOT NULL,
                timestamp_relativo_ms integer DEFAULT 0 NOT NULL,
                status_passo public.tp_status_passo DEFAULT 'PENDENTE'::public.tp_status_passo NOT NULL,
                numero_passo smallint NOT NULL,
                caminho_captura_tela text NULL,
                detalhes_erro text NULL,
                CONSTRAINT pk_passos_execucao PRIMARY KEY (id),
                CONSTRAINT ck_passos_execucao_tempos_positivos CHECK ((duracao_ms >= 0) AND (timestamp_relativo_ms >= 0))
            ) WITH (fillfactor='85');

            CREATE TABLE IF NOT EXISTS public.tb_midias_execucao (
                expira_em timestamp with time zone NOT NULL,
                tamanho_bytes bigint DEFAULT 0 NOT NULL,
                id integer GENERATED ALWAYS AS IDENTITY (START WITH 1 INCREMENT BY 1),
                execucao_teste_id integer NOT NULL,
                tipo_midia public.tp_tipo_midia NOT NULL,
                esta_expurgado boolean DEFAULT false NOT NULL,
                caminho_armazenamento text NOT NULL,
                CONSTRAINT pk_midias_execucao PRIMARY KEY (id),
                CONSTRAINT ck_midias_tamanho_positivo CHECK (tamanho_bytes >= 0)
            );

            CREATE TABLE IF NOT EXISTS public.tb_avaliacoes_dod (
                assinado_em timestamp with time zone DEFAULT now() NOT NULL,
                avaliado_por_usuario_id uuid NOT NULL,
                id integer GENERATED ALWAYS AS IDENTITY (START WITH 1 INCREMENT BY 1),
                execucao_teste_id integer NOT NULL,
                decisao_parecer public.tp_decisao_dod NOT NULL,
                hash_assinatura text NOT NULL,
                justificativa_tecnica text NOT NULL,
                CONSTRAINT pk_avaliacoes_dod PRIMARY KEY (id),
                CONSTRAINT ck_avaliacoes_dod_justificativa_minima CHECK (char_length(TRIM(BOTH FROM justificativa_tecnica)) >= 20)
            );

            CREATE TABLE IF NOT EXISTS public.tb_logs_auditoria (
                id bigint GENERATED ALWAYS AS IDENTITY (START WITH 1 INCREMENT BY 1),
                criado_em timestamp with time zone DEFAULT now() NOT NULL,
                usuario_id uuid NULL,
                endereco_ip inet NOT NULL,
                nome_acao text NOT NULL,
                recurso_afetado text NOT NULL,
                agente_usuario text NULL,
                dados_detalhes_json jsonb NULL,
                CONSTRAINT pk_logs_auditoria PRIMARY KEY (id)
            );

            CREATE TABLE IF NOT EXISTS public.tb_logs_auto_cura (
                criado_em timestamp with time zone DEFAULT now() NOT NULL,
                revisado_por_usuario_id uuid NULL,
                id integer GENERATED ALWAYS AS IDENTITY (START WITH 1 INCREMENT BY 1),
                passo_execucao_id integer NOT NULL,
                status_homologacao public.tp_status_homologacao_cura DEFAULT 'PENDENTE_REVISAO'::public.tp_status_homologacao_cura NOT NULL,
                pontuacao_confianca numeric(4,3) NOT NULL,
                seletor_original text NOT NULL,
                seletor_curado text NOT NULL,
                justificativa_revisao text NULL,
                CONSTRAINT pk_logs_auto_cura PRIMARY KEY (id),
                CONSTRAINT ck_logs_auto_cura_confianca CHECK ((pontuacao_confianca >= 0.000) AND (pontuacao_confianca <= 1.000))
            );

            CREATE TABLE IF NOT EXISTS public.tb_mapeamentos_dependencia (
                id integer GENERATED ALWAYS AS IDENTITY (START WITH 1 INCREMENT BY 1),
                projeto_id integer NOT NULL,
                plano_teste_id integer NOT NULL,
                tipo_camada public.tp_camada_arquitetural DEFAULT 'FRONTEND'::public.tp_camada_arquitetural NOT NULL,
                padrao_arquivo_origem text NOT NULL,
                CONSTRAINT pk_mapeamentos_dependencia PRIMARY KEY (id)
            );

            CREATE TABLE IF NOT EXISTS public.tb_tokens_atualizacao (
                expira_em timestamp with time zone NOT NULL,
                substituido_em timestamp with time zone NULL,
                id uuid DEFAULT gen_random_uuid() NOT NULL,
                usuario_id uuid NOT NULL,
                esta_revogado boolean DEFAULT false NOT NULL,
                hash_token text NOT NULL,
                CONSTRAINT pk_tokens_atualizacao PRIMARY KEY (id),
                CONSTRAINT uq_tokens_atualizacao_hash UNIQUE (hash_token),
                CONSTRAINT ck_tokens_hash_sha256 CHECK (char_length(hash_token) = 64)
            ) WITH (fillfactor='85');

            CREATE INDEX IF NOT EXISTS idx_avaliacoes_dod_avaliador_id ON public.tb_avaliacoes_dod USING btree (avaliado_por_usuario_id);
            CREATE INDEX IF NOT EXISTS idx_avaliacoes_dod_execucao_id ON public.tb_avaliacoes_dod USING btree (execucao_teste_id);
            CREATE INDEX IF NOT EXISTS idx_commits_git_hash ON public.tb_commits_git USING btree (hash_commit);
            CREATE INDEX IF NOT EXISTS idx_commits_git_repositorio_data ON public.tb_commits_git USING btree (repositorio_id, data_commit DESC);
            CREATE INDEX IF NOT EXISTS idx_execucoes_teste_commit_id ON public.tb_execucoes_teste USING btree (commit_git_id);
            CREATE INDEX IF NOT EXISTS idx_execucoes_teste_dashboard ON public.tb_execucoes_teste USING btree (iniciado_em DESC, status_execucao, status_dod);
            CREATE INDEX IF NOT EXISTS idx_execucoes_teste_plano_id ON public.tb_execucoes_teste USING btree (plano_teste_id);
            CREATE INDEX IF NOT EXISTS idx_logs_auditoria_criado_em ON public.tb_logs_auditoria USING btree (criado_em DESC);
            CREATE INDEX IF NOT EXISTS idx_logs_auditoria_detalhes_gin ON public.tb_logs_auditoria USING gin (dados_detalhes_json jsonb_path_ops) WHERE (dados_detalhes_json IS NOT NULL);
            CREATE INDEX IF NOT EXISTS idx_logs_auditoria_usuario_id ON public.tb_logs_auditoria USING btree (usuario_id, criado_em DESC) WHERE (usuario_id IS NOT NULL);
            CREATE INDEX IF NOT EXISTS idx_logs_auto_cura_fila_pendente ON public.tb_logs_auto_cura USING btree (criado_em DESC) WHERE (status_homologacao = 'PENDENTE_REVISAO'::public.tp_status_homologacao_cura);
            CREATE INDEX IF NOT EXISTS idx_logs_auto_cura_passo_exec_id ON public.tb_logs_auto_cura USING btree (passo_execucao_id);
            CREATE INDEX IF NOT EXISTS idx_logs_auto_cura_revisor_id ON public.tb_logs_auto_cura USING btree (revisado_por_usuario_id);
            CREATE INDEX IF NOT EXISTS idx_mapeamentos_dep_plano_teste_id ON public.tb_mapeamentos_dependencia USING btree (plano_teste_id);
            CREATE INDEX IF NOT EXISTS idx_mapeamentos_dep_projeto_camada ON public.tb_mapeamentos_dependencia USING btree (projeto_id, tipo_camada);
            CREATE INDEX IF NOT EXISTS idx_midias_execucao_teste_id ON public.tb_midias_execucao USING btree (execucao_teste_id);
            CREATE INDEX IF NOT EXISTS idx_midias_pendentes_expurgo ON public.tb_midias_execucao USING btree (expira_em) WHERE (esta_expurgado = false);
            CREATE INDEX IF NOT EXISTS idx_passos_execucao_passo_teste_id ON public.tb_passos_execucao USING btree (passo_teste_id);
            CREATE INDEX IF NOT EXISTS idx_passos_execucao_sync_rca ON public.tb_passos_execucao USING btree (execucao_teste_id, timestamp_relativo_ms) INCLUDE (numero_passo, status_passo, duracao_ms);
            CREATE INDEX IF NOT EXISTS idx_planos_teste_projeto_id ON public.tb_planos_teste USING btree (projeto_id);
            CREATE INDEX IF NOT EXISTS idx_projetos_usuarios_usuario_id ON public.tb_projetos_usuarios USING btree (usuario_id);
            CREATE INDEX IF NOT EXISTS idx_repositorios_git_projeto_id ON public.tb_repositorios_git USING btree (projeto_id);
            CREATE INDEX IF NOT EXISTS idx_tokens_atualizacao_usuario_ativos ON public.tb_tokens_atualizacao USING btree (usuario_id, expira_em) WHERE (esta_revogado = false);
            CREATE INDEX IF NOT EXISTS idx_usuarios_perfil_id ON public.tb_usuarios USING btree (perfil_id);

            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_avaliacoes_dod_avaliador') THEN
                    ALTER TABLE ONLY public.tb_avaliacoes_dod
                        ADD CONSTRAINT fk_avaliacoes_dod_avaliador FOREIGN KEY (avaliado_por_usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE RESTRICT;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_avaliacoes_dod_execucao') THEN
                    ALTER TABLE ONLY public.tb_avaliacoes_dod
                        ADD CONSTRAINT fk_avaliacoes_dod_execucao FOREIGN KEY (execucao_teste_id) REFERENCES public.tb_execucoes_teste(id) ON DELETE CASCADE;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_commits_git_repositorio') THEN
                    ALTER TABLE ONLY public.tb_commits_git
                        ADD CONSTRAINT fk_commits_git_repositorio FOREIGN KEY (repositorio_id) REFERENCES public.tb_repositorios_git(id) ON DELETE CASCADE;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_execucoes_teste_commit') THEN
                    ALTER TABLE ONLY public.tb_execucoes_teste
                        ADD CONSTRAINT fk_execucoes_teste_commit FOREIGN KEY (commit_git_id) REFERENCES public.tb_commits_git(id) ON DELETE SET NULL;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_execucoes_teste_plano') THEN
                    ALTER TABLE ONLY public.tb_execucoes_teste
                        ADD CONSTRAINT fk_execucoes_teste_plano FOREIGN KEY (plano_teste_id) REFERENCES public.tb_planos_teste(id) ON DELETE SET NULL;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_logs_auditoria_usuario') THEN
                    ALTER TABLE ONLY public.tb_logs_auditoria
                        ADD CONSTRAINT fk_logs_auditoria_usuario FOREIGN KEY (usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE SET NULL;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_logs_auto_cura_passo_exec') THEN
                    ALTER TABLE ONLY public.tb_logs_auto_cura
                        ADD CONSTRAINT fk_logs_auto_cura_passo_exec FOREIGN KEY (passo_execucao_id) REFERENCES public.tb_passos_execucao(id) ON DELETE CASCADE;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_logs_auto_cura_revisor') THEN
                    ALTER TABLE ONLY public.tb_logs_auto_cura
                        ADD CONSTRAINT fk_logs_auto_cura_revisor FOREIGN KEY (revisado_por_usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE SET NULL;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_mapeamentos_dep_plano_teste') THEN
                    ALTER TABLE ONLY public.tb_mapeamentos_dependencia
                        ADD CONSTRAINT fk_mapeamentos_dep_plano_teste FOREIGN KEY (plano_teste_id) REFERENCES public.tb_planos_teste(id) ON DELETE CASCADE;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_mapeamentos_dep_projeto') THEN
                    ALTER TABLE ONLY public.tb_mapeamentos_dependencia
                        ADD CONSTRAINT fk_mapeamentos_dep_projeto FOREIGN KEY (projeto_id) REFERENCES public.tb_projetos(id) ON DELETE CASCADE;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_midias_execucao_teste') THEN
                    ALTER TABLE ONLY public.tb_midias_execucao
                        ADD CONSTRAINT fk_midias_execucao_teste FOREIGN KEY (execucao_teste_id) REFERENCES public.tb_execucoes_teste(id) ON DELETE CASCADE;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_passos_execucao_execucao') THEN
                    ALTER TABLE ONLY public.tb_passos_execucao
                        ADD CONSTRAINT fk_passos_execucao_execucao FOREIGN KEY (execucao_teste_id) REFERENCES public.tb_execucoes_teste(id) ON DELETE CASCADE;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_passos_execucao_passo') THEN
                    ALTER TABLE ONLY public.tb_passos_execucao
                        ADD CONSTRAINT fk_passos_execucao_passo FOREIGN KEY (passo_teste_id) REFERENCES public.tb_passos_teste(id) ON DELETE SET NULL;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_passos_teste_plano') THEN
                    ALTER TABLE ONLY public.tb_passos_teste
                        ADD CONSTRAINT fk_passos_teste_plano FOREIGN KEY (plano_teste_id) REFERENCES public.tb_planos_teste(id) ON DELETE CASCADE;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_planos_teste_projeto') THEN
                    ALTER TABLE ONLY public.tb_planos_teste
                        ADD CONSTRAINT fk_planos_teste_projeto FOREIGN KEY (projeto_id) REFERENCES public.tb_projetos(id) ON DELETE CASCADE;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_projetos_usuarios_projeto') THEN
                    ALTER TABLE ONLY public.tb_projetos_usuarios
                        ADD CONSTRAINT fk_projetos_usuarios_projeto FOREIGN KEY (projeto_id) REFERENCES public.tb_projetos(id) ON DELETE CASCADE;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_projetos_usuarios_usuario') THEN
                    ALTER TABLE ONLY public.tb_projetos_usuarios
                        ADD CONSTRAINT fk_projetos_usuarios_usuario FOREIGN KEY (usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE CASCADE;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_repositorios_git_projeto') THEN
                    ALTER TABLE ONLY public.tb_repositorios_git
                        ADD CONSTRAINT fk_repositorios_git_projeto FOREIGN KEY (projeto_id) REFERENCES public.tb_projetos(id) ON DELETE CASCADE;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_tokens_atualizacao_usuario') THEN
                    ALTER TABLE ONLY public.tb_tokens_atualizacao
                        ADD CONSTRAINT fk_tokens_atualizacao_usuario FOREIGN KEY (usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE CASCADE;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_usuarios_perfil') THEN
                    ALTER TABLE ONLY public.tb_usuarios
                        ADD CONSTRAINT fk_usuarios_perfil FOREIGN KEY (perfil_id) REFERENCES public.tb_perfis(id) ON DELETE RESTRICT;
                END IF;
            END $$;

            CREATE OR REPLACE FUNCTION public.fn_homologar_dod_qa() RETURNS trigger
                LANGUAGE plpgsql
                AS $$
            DECLARE
                v_tem_permissao BOOLEAN;
            BEGIN
                SELECT EXISTS (
                    SELECT 1
                      FROM public.tb_usuarios u
                      JOIN public.tb_perfis p ON p.id = u.perfil_id
                     WHERE u.id = NEW.avaliado_por_usuario_id
                       AND p.nome::text IN ('QA', 'ADMIN')
                ) INTO v_tem_permissao;

                IF NOT v_tem_permissao THEN
                    RAISE EXCEPTION 'Violação de RBAC (RN12): Apenas usuários com perfil QA ou ADMIN podem homologar exceções de DoD.'
                        USING ERRCODE = 'insufficient_privilege';
                END IF;

                UPDATE public.tb_execucoes_teste
                   SET status_dod = CASE
                                        WHEN NEW.decisao_parecer::text = 'APROVADO_POR_QA' THEN 'APROVADO_POR_QA'::public.tp_status_dod
                                        ELSE 'REPROVADO_POR_QA'::public.tp_status_dod
                                    END
                 WHERE id = NEW.execucao_teste_id;

                RETURN NEW;
            END;
            $$;

            CREATE OR REPLACE FUNCTION public.fn_sincronizar_metricas_execucao() RETURNS trigger
                LANGUAGE plpgsql
                AS $$
            DECLARE
                v_aprovados       SMALLINT;
                v_falhos          SMALLINT;
                v_curados         SMALLINT;
                v_ignorados       SMALLINT;
                v_falhas_criticas SMALLINT;
                v_pendentes       SMALLINT;
                v_novo_status     public.tp_status_execucao;
                v_novo_dod        public.tp_status_dod;
            BEGIN
                SELECT
                    COUNT(*) FILTER (WHERE pe.status_passo::text = 'APROVADO')::SMALLINT,
                    COUNT(*) FILTER (WHERE pe.status_passo::text = 'FALHO')::SMALLINT,
                    COUNT(*) FILTER (WHERE pe.status_passo::text = 'APROVADO_COM_CURA')::SMALLINT,
                    COUNT(*) FILTER (WHERE pe.status_passo::text = 'IGNORADO')::SMALLINT,
                    COUNT(*) FILTER (WHERE pe.status_passo::text = 'FALHO' AND COALESCE(pt.eh_criterio_critico_dod, TRUE) = TRUE)::SMALLINT,
                    COUNT(*) FILTER (WHERE pe.status_passo::text IN ('PENDENTE', 'EXECUTANDO'))::SMALLINT
                INTO
                    v_aprovados, v_falhos, v_curados, v_ignorados, v_falhas_criticas, v_pendentes
                FROM public.tb_passos_execucao pe
                LEFT JOIN public.tb_passos_teste pt ON pt.id = pe.passo_teste_id
                WHERE pe.execucao_teste_id = NEW.execucao_teste_id;

                IF v_pendentes > 0 THEN
                    v_novo_status := 'EXECUTANDO'::public.tp_status_execucao;
                    v_novo_dod    := 'PENDENTE'::public.tp_status_dod;
                ELSIF v_falhas_criticas > 0 THEN
                    v_novo_status := 'FALHO'::public.tp_status_execucao;
                    v_novo_dod    := 'IMPEDITIVO_BLOCKER'::public.tp_status_dod;
                ELSIF v_falhos > 0 OR v_curados > 0 THEN
                    v_novo_status := 'APROVADO'::public.tp_status_execucao;
                    v_novo_dod    := 'AVISO_DOD'::public.tp_status_dod;
                ELSE
                    v_novo_status := 'APROVADO'::public.tp_status_execucao;
                    v_novo_dod    := 'APROVADO'::public.tp_status_dod;
                END IF;

                UPDATE public.tb_execucoes_teste
                   SET passos_aprovados    = v_aprovados,
                       passos_falhos       = v_falhos,
                       passos_auto_curados = v_curados,
                       passos_ignorados    = v_ignorados,
                       status_execucao     = v_novo_status,
                       status_dod          = v_novo_dod,
                       finalizado_em       = CASE WHEN v_pendentes = 0 THEN now() ELSE finalizado_em END
                 WHERE id = NEW.execucao_teste_id;

                RETURN NEW;
            END;
            $$;

            DROP TRIGGER IF EXISTS trg_homologar_dod_qa ON public.tb_avaliacoes_dod;
            CREATE TRIGGER trg_homologar_dod_qa
                BEFORE INSERT ON public.tb_avaliacoes_dod
                FOR EACH ROW EXECUTE FUNCTION public.fn_homologar_dod_qa();

            DROP TRIGGER IF EXISTS trg_sincronizar_metricas_execucao ON public.tb_passos_execucao;
            CREATE TRIGGER trg_sincronizar_metricas_execucao
                AFTER INSERT OR UPDATE OF status_passo ON public.tb_passos_execucao
                FOR EACH ROW EXECUTE FUNCTION public.fn_sincronizar_metricas_execucao();

            INSERT INTO public.tb_perfis (id, nome, descricao)
            OVERRIDING SYSTEM VALUE
            VALUES
                (1, 'DEV',   'Desenvolvedor: submissão de diffs, disparos manuais e visualização de RCA'),
                (2, 'QA',    'Analista de Qualidade: governança de suítes, DoD e homologação de Self-Healing'),
                (3, 'ADMIN', 'Administrador: controle de usuários, repositórios e infraestrutura')
            ON CONFLICT DO NOTHING;

            SELECT setval(
                pg_get_serial_sequence('public.tb_perfis', 'id'),
                COALESCE((SELECT MAX(id) FROM public.tb_perfis), 1),
                true
            );
            """;
    }
}
