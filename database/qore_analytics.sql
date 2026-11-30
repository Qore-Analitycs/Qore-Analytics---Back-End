-- =============================================================================
-- QORE ANALYTICS — SCRIPT COMPLETO DO BANCO DE DADOS (POSTGRESQL 15+)
-- =============================================================================
-- Pronto para execução direta no pgAdmin (Query Tool) ou psql em um banco vazio
-- (ou para recriar do zero o schema public).
-- Contém:
--   1. Extensão pgcrypto + todos os ENUMs (tp_*)
--   2. Funções e Triggers de negócio (fn_homologar_dod_qa, fn_sincronizar_metricas_execucao)
--   3. Todas as tabelas atualizadas (incluindo tb_empresas, assinatura_padrao,
--      assinatura_imagem, termo_aceito, endereco_ip, conteudo_base64,
--      hash_commit e índice único 1:1 usuário -> projeto em tb_projetos_usuarios)
--   4. Constraints, FKs e Índices de performance
--   5. Dados iniciais (perfis, empresas base, usuários com hash SHA-256 compatível
--      com a API, projetos, vínculos e plano inicial)
-- =============================================================================

SET statement_timeout = 0;
SET lock_timeout = 0;
SET idle_in_transaction_session_timeout = 0;
SET client_encoding = 'UTF8';
SET standard_conforming_strings = on;
SET check_function_bodies = false;
SET client_min_messages = warning;
SET row_security = off;

SET search_path = public;

-- -----------------------------------------------------------------------------
-- Limpeza segura (idempotente para recriação limpa do schema)
-- -----------------------------------------------------------------------------
DROP FUNCTION IF EXISTS public.fn_sincronizar_metricas_execucao() CASCADE;
DROP FUNCTION IF EXISTS public.fn_homologar_dod_qa() CASCADE;

DROP TABLE IF EXISTS public.tb_tokens_atualizacao CASCADE;
DROP TABLE IF EXISTS public.tb_logs_auto_cura CASCADE;
DROP TABLE IF EXISTS public.tb_logs_auditoria CASCADE;
DROP TABLE IF EXISTS public.tb_avaliacoes_dod CASCADE;
DROP TABLE IF EXISTS public.tb_midias_execucao CASCADE;
DROP TABLE IF EXISTS public.tb_passos_execucao CASCADE;
DROP TABLE IF EXISTS public.tb_execucoes_teste CASCADE;
DROP TABLE IF EXISTS public.tb_mapeamentos_dependencia CASCADE;
DROP TABLE IF EXISTS public.tb_passos_teste CASCADE;
DROP TABLE IF EXISTS public.tb_planos_teste CASCADE;
DROP TABLE IF EXISTS public.tb_commits_git CASCADE;
DROP TABLE IF EXISTS public.tb_repositorios_git CASCADE;
DROP TABLE IF EXISTS public.tb_projetos_usuarios CASCADE;
DROP TABLE IF EXISTS public.tb_projetos CASCADE;
DROP TABLE IF EXISTS public.tb_empresas CASCADE;
DROP TABLE IF EXISTS public.tb_usuarios CASCADE;
DROP TABLE IF EXISTS public.tb_perfis CASCADE;

DROP TYPE IF EXISTS public.tp_tipo_teste CASCADE;
DROP TYPE IF EXISTS public.tp_tipo_midia CASCADE;
DROP TYPE IF EXISTS public.tp_tipo_alteracao_git CASCADE;
DROP TYPE IF EXISTS public.tp_status_passo CASCADE;
DROP TYPE IF EXISTS public.tp_status_homologacao_cura CASCADE;
DROP TYPE IF EXISTS public.tp_status_execucao CASCADE;
DROP TYPE IF EXISTS public.tp_status_dod CASCADE;
DROP TYPE IF EXISTS public.tp_perfil_usuario CASCADE;
DROP TYPE IF EXISTS public.tp_decisao_dod CASCADE;
DROP TYPE IF EXISTS public.tp_camada_arquitetural CASCADE;
DROP TYPE IF EXISTS public.tp_empresa CASCADE;

-- -----------------------------------------------------------------------------
-- 1. Extensão e ENUMs
-- -----------------------------------------------------------------------------
CREATE EXTENSION IF NOT EXISTS pgcrypto WITH SCHEMA public;

CREATE TYPE public.tp_camada_arquitetural AS ENUM (
    'FRONTEND',
    'BACKEND',
    'INFRA'
);

CREATE TYPE public.tp_decisao_dod AS ENUM (
    'APROVADO_POR_QA',
    'REPROVADO_POR_QA'
);

CREATE TYPE public.tp_perfil_usuario AS ENUM (
    'DEV',
    'QA',
    'ADMIN'
);

CREATE TYPE public.tp_status_dod AS ENUM (
    'PENDENTE',
    'APROVADO',
    'AVISO_DOD',
    'IMPEDITIVO_BLOCKER',
    'APROVADO_POR_QA',
    'REPROVADO_POR_QA'
);

CREATE TYPE public.tp_status_execucao AS ENUM (
    'PENDENTE',
    'EXECUTANDO',
    'APROVADO',
    'FALHO',
    'ABORTADO_TIMEOUT',
    'ISENTO_NAO_CODIGO'
);

CREATE TYPE public.tp_status_homologacao_cura AS ENUM (
    'PENDENTE_REVISAO',
    'APROVADO',
    'REJEITADO'
);

CREATE TYPE public.tp_status_passo AS ENUM (
    'PENDENTE',
    'EXECUTANDO',
    'APROVADO',
    'FALHO',
    'APROVADO_COM_CURA',
    'IGNORADO'
);

CREATE TYPE public.tp_tipo_alteracao_git AS ENUM (
    'ADICIONADO',
    'MODIFICADO',
    'REMOVIDO',
    'RENOMEADO'
);

CREATE TYPE public.tp_tipo_midia AS ENUM (
    'VIDEO_WEBM',
    'RASTRO_PLAYWRIGHT',
    'IMAGEM'
);

CREATE TYPE public.tp_tipo_teste AS ENUM (
    'FUNCIONAL',
    'REGRESSAO',
    'NEGATIVO',
    'BORDA',
    'SEGURANCA'
);

CREATE TYPE public.tp_empresa AS ENUM (
    'ALFA_SOLUCOES',
    'BETA_SISTEMAS',
    'GAMA_TECNOLOGIA'
);

-- -----------------------------------------------------------------------------
-- 2. Tabelas Base
-- -----------------------------------------------------------------------------
CREATE TABLE public.tb_perfis (
    id smallint GENERATED ALWAYS AS IDENTITY NOT NULL,
    nome public.tp_perfil_usuario NOT NULL,
    descricao text NOT NULL,
    CONSTRAINT pk_perfis PRIMARY KEY (id),
    CONSTRAINT uq_perfis_nome UNIQUE (nome)
);

CREATE TABLE public.tb_empresas (
    id integer GENERATED ALWAYS AS IDENTITY NOT NULL,
    nome text NOT NULL,
    codigo text NOT NULL,
    criado_em timestamp with time zone DEFAULT now() NOT NULL,
    CONSTRAINT pk_empresas PRIMARY KEY (id),
    CONSTRAINT ck_empresas_nome_tamanho CHECK (char_length(btrim(nome)) BETWEEN 2 AND 120)
);

CREATE UNIQUE INDEX uq_empresas_nome_normalizado
    ON public.tb_empresas (lower(btrim(nome)));

CREATE UNIQUE INDEX uq_empresas_codigo
    ON public.tb_empresas (codigo);

CREATE TABLE public.tb_usuarios (
    criado_em timestamp with time zone DEFAULT now() NOT NULL,
    id uuid DEFAULT gen_random_uuid() NOT NULL,
    esta_ativo boolean DEFAULT true NOT NULL,
    nome text NOT NULL,
    email text NOT NULL,
    hash_senha bytea NOT NULL,
    perfil_id smallint DEFAULT 1 NOT NULL,
    foto_caminho text,
    assinatura_padrao text,
    CONSTRAINT pk_usuarios PRIMARY KEY (id),
    CONSTRAINT uq_usuarios_email UNIQUE (email),
    CONSTRAINT fk_usuarios_perfil FOREIGN KEY (perfil_id) REFERENCES public.tb_perfis(id) ON DELETE RESTRICT,
    CONSTRAINT ck_usuarios_email_minusculo CHECK ((email = lower(email)) AND (char_length(email) BETWEEN 5 AND 150)),
    CONSTRAINT ck_usuarios_nome_tamanho CHECK (char_length(btrim(nome)) BETWEEN 2 AND 120)
)
WITH (fillfactor='90');

CREATE INDEX idx_usuarios_perfil_id
    ON public.tb_usuarios USING btree (perfil_id);

CREATE TABLE public.tb_projetos (
    criado_em timestamp with time zone DEFAULT now() NOT NULL,
    id integer GENERATED ALWAYS AS IDENTITY NOT NULL,
    nome text NOT NULL,
    url_alvo text,
    url_swagger text,
    empresa_id integer DEFAULT 1 NOT NULL,
    ativo boolean DEFAULT true NOT NULL,
    CONSTRAINT pk_projetos PRIMARY KEY (id),
    CONSTRAINT fk_projetos_empresa FOREIGN KEY (empresa_id) REFERENCES public.tb_empresas(id) ON DELETE RESTRICT,
    CONSTRAINT ck_projetos_nome_tamanho CHECK (char_length(btrim(nome)) BETWEEN 2 AND 150),
    CONSTRAINT ck_projetos_url_alvo_tamanho CHECK ((url_alvo IS NULL) OR (char_length(url_alvo) <= 300))
);

CREATE INDEX idx_projetos_empresa_ativo
    ON public.tb_projetos USING btree (empresa_id, ativo);

-- Vínculo Projeto <-> Usuário (máximo 1 projeto por usuário garantido por uq_projetos_usuarios_usuario_unico)
CREATE TABLE public.tb_projetos_usuarios (
    atribuido_em timestamp with time zone DEFAULT now() NOT NULL,
    projeto_id integer NOT NULL,
    usuario_id uuid NOT NULL,
    CONSTRAINT pk_projetos_usuarios PRIMARY KEY (projeto_id, usuario_id),
    CONSTRAINT fk_projetos_usuarios_projeto FOREIGN KEY (projeto_id) REFERENCES public.tb_projetos(id) ON DELETE CASCADE,
    CONSTRAINT fk_projetos_usuarios_usuario FOREIGN KEY (usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE CASCADE
);

CREATE INDEX idx_projetos_usuarios_usuario_id
    ON public.tb_projetos_usuarios USING btree (usuario_id);

CREATE UNIQUE INDEX uq_projetos_usuarios_usuario_unico
    ON public.tb_projetos_usuarios (usuario_id);

-- -----------------------------------------------------------------------------
-- 3. Repositórios, Commits, Planos e Passos
-- -----------------------------------------------------------------------------
CREATE TABLE public.tb_repositorios_git (
    id integer GENERATED ALWAYS AS IDENTITY NOT NULL,
    projeto_id integer NOT NULL,
    esta_ativo boolean DEFAULT true NOT NULL,
    url_repositorio text NOT NULL,
    segredo_webhook_criptografado text NOT NULL,
    branch_padrao text DEFAULT 'main'::text NOT NULL,
    hash_commit text,
    CONSTRAINT pk_repositorios_git PRIMARY KEY (id),
    CONSTRAINT fk_repositorios_git_projeto FOREIGN KEY (projeto_id) REFERENCES public.tb_projetos(id) ON DELETE CASCADE,
    CONSTRAINT ck_repositorios_branch_tamanho CHECK (char_length(branch_padrao) <= 100),
    CONSTRAINT ck_repositorios_url_tamanho CHECK (char_length(url_repositorio) <= 255)
);

CREATE INDEX idx_repositorios_git_projeto_id
    ON public.tb_repositorios_git USING btree (projeto_id);

CREATE TABLE public.tb_commits_git (
    data_commit timestamp with time zone DEFAULT now() NOT NULL,
    id integer GENERATED ALWAYS AS IDENTITY NOT NULL,
    repositorio_id integer NOT NULL,
    hash_commit text NOT NULL,
    nome_branch text NOT NULL,
    nome_autor text NOT NULL,
    mensagem text NOT NULL,
    CONSTRAINT pk_commits_git PRIMARY KEY (id),
    CONSTRAINT fk_commits_git_repositorio FOREIGN KEY (repositorio_id) REFERENCES public.tb_repositorios_git(id) ON DELETE CASCADE,
    CONSTRAINT ck_commits_git_hash_tamanho CHECK (char_length(hash_commit) BETWEEN 7 AND 64)
);

CREATE INDEX idx_commits_git_hash
    ON public.tb_commits_git USING btree (hash_commit);

CREATE INDEX idx_commits_git_repositorio_data
    ON public.tb_commits_git USING btree (repositorio_id, data_commit DESC);

CREATE TABLE public.tb_planos_teste (
    criado_em timestamp with time zone DEFAULT now() NOT NULL,
    id integer GENERATED ALWAYS AS IDENTITY NOT NULL,
    projeto_id integer NOT NULL,
    titulo text NOT NULL,
    url_alvo text NOT NULL,
    modelo_ia_utilizado text,
    prompt_origem text,
    CONSTRAINT pk_planos_teste PRIMARY KEY (id),
    CONSTRAINT fk_planos_teste_projeto FOREIGN KEY (projeto_id) REFERENCES public.tb_projetos(id) ON DELETE CASCADE,
    CONSTRAINT ck_planos_teste_titulo_tamanho CHECK (char_length(btrim(titulo)) BETWEEN 3 AND 200)
);

CREATE INDEX idx_planos_teste_projeto_id
    ON public.tb_planos_teste USING btree (projeto_id);

CREATE TABLE public.tb_passos_teste (
    id integer GENERATED ALWAYS AS IDENTITY NOT NULL,
    plano_teste_id integer NOT NULL,
    tipo_teste public.tp_tipo_teste DEFAULT 'FUNCIONAL'::public.tp_tipo_teste NOT NULL,
    numero_passo smallint NOT NULL,
    eh_seletor_estrito boolean DEFAULT false NOT NULL,
    eh_criterio_critico_dod boolean DEFAULT true NOT NULL,
    codigo_identificador text,
    titulo_passo text NOT NULL,
    acao_execucao text NOT NULL,
    resultado_esperado text,
    CONSTRAINT pk_passos_teste PRIMARY KEY (id),
    CONSTRAINT uq_passos_teste_ordem UNIQUE (plano_teste_id, numero_passo),
    CONSTRAINT fk_passos_teste_plano FOREIGN KEY (plano_teste_id) REFERENCES public.tb_planos_teste(id) ON DELETE CASCADE,
    CONSTRAINT ck_passos_teste_numero_positivo CHECK (numero_passo > 0)
);

CREATE TABLE public.tb_mapeamentos_dependencia (
    id integer GENERATED ALWAYS AS IDENTITY NOT NULL,
    projeto_id integer NOT NULL,
    plano_teste_id integer NOT NULL,
    tipo_camada public.tp_camada_arquitetural DEFAULT 'FRONTEND'::public.tp_camada_arquitetural NOT NULL,
    padrao_arquivo_origem text NOT NULL,
    CONSTRAINT pk_mapeamentos_dependencia PRIMARY KEY (id),
    CONSTRAINT fk_mapeamentos_dep_plano_teste FOREIGN KEY (plano_teste_id) REFERENCES public.tb_planos_teste(id) ON DELETE CASCADE,
    CONSTRAINT fk_mapeamentos_dep_projeto FOREIGN KEY (projeto_id) REFERENCES public.tb_projetos(id) ON DELETE CASCADE
);

CREATE INDEX idx_mapeamentos_dep_plano_teste_id
    ON public.tb_mapeamentos_dependencia USING btree (plano_teste_id);

CREATE INDEX idx_mapeamentos_dep_projeto_camada
    ON public.tb_mapeamentos_dependencia USING btree (projeto_id, tipo_camada);

-- -----------------------------------------------------------------------------
-- 4. Execuções, Passos Executados, Mídias, DoD, Auditoria e Tokens
-- -----------------------------------------------------------------------------
CREATE TABLE public.tb_execucoes_teste (
    iniciado_em timestamp with time zone DEFAULT now() NOT NULL,
    finalizado_em timestamp with time zone,
    id integer GENERATED ALWAYS AS IDENTITY NOT NULL,
    plano_teste_id integer,
    commit_git_id integer,
    status_execucao public.tp_status_execucao DEFAULT 'PENDENTE'::public.tp_status_execucao NOT NULL,
    status_dod public.tp_status_dod DEFAULT 'PENDENTE'::public.tp_status_dod NOT NULL,
    passos_aprovados smallint DEFAULT 0 NOT NULL,
    passos_falhos smallint DEFAULT 0 NOT NULL,
    passos_auto_curados smallint DEFAULT 0 NOT NULL,
    passos_ignorados smallint DEFAULT 0 NOT NULL,
    total_passos smallint GENERATED ALWAYS AS ((((passos_aprovados + passos_falhos) + passos_auto_curados) + passos_ignorados)) STORED,
    logs_brutos text,
    CONSTRAINT pk_execucoes_teste PRIMARY KEY (id),
    CONSTRAINT fk_execucoes_teste_commit FOREIGN KEY (commit_git_id) REFERENCES public.tb_commits_git(id) ON DELETE SET NULL,
    CONSTRAINT fk_execucoes_teste_plano FOREIGN KEY (plano_teste_id) REFERENCES public.tb_planos_teste(id) ON DELETE SET NULL,
    CONSTRAINT ck_execucoes_contadores_positivos CHECK ((passos_aprovados >= 0) AND (passos_falhos >= 0) AND (passos_auto_curados >= 0) AND (passos_ignorados >= 0))
)
WITH (fillfactor='85');

CREATE INDEX idx_execucoes_teste_commit_id
    ON public.tb_execucoes_teste USING btree (commit_git_id);

CREATE INDEX idx_execucoes_teste_dashboard
    ON public.tb_execucoes_teste USING btree (iniciado_em DESC, status_execucao, status_dod);

CREATE INDEX idx_execucoes_teste_plano_id
    ON public.tb_execucoes_teste USING btree (plano_teste_id);

CREATE TABLE public.tb_passos_execucao (
    id integer GENERATED ALWAYS AS IDENTITY NOT NULL,
    execucao_teste_id integer NOT NULL,
    passo_teste_id integer,
    duracao_ms integer DEFAULT 0 NOT NULL,
    timestamp_relativo_ms integer DEFAULT 0 NOT NULL,
    status_passo public.tp_status_passo DEFAULT 'PENDENTE'::public.tp_status_passo NOT NULL,
    numero_passo smallint NOT NULL,
    caminho_captura_tela text,
    detalhes_erro text,
    CONSTRAINT pk_passos_execucao PRIMARY KEY (id),
    CONSTRAINT fk_passos_execucao_execucao FOREIGN KEY (execucao_teste_id) REFERENCES public.tb_execucoes_teste(id) ON DELETE CASCADE,
    CONSTRAINT fk_passos_execucao_passo FOREIGN KEY (passo_teste_id) REFERENCES public.tb_passos_teste(id) ON DELETE SET NULL,
    CONSTRAINT ck_passos_execucao_tempos_positivos CHECK ((duracao_ms >= 0) AND (timestamp_relativo_ms >= 0))
)
WITH (fillfactor='85');

CREATE INDEX idx_passos_execucao_passo_teste_id
    ON public.tb_passos_execucao USING btree (passo_teste_id);

CREATE INDEX idx_passos_execucao_sync_rca
    ON public.tb_passos_execucao USING btree (execucao_teste_id, timestamp_relativo_ms) INCLUDE (numero_passo, status_passo, duracao_ms);

CREATE TABLE public.tb_midias_execucao (
    expira_em timestamp with time zone NOT NULL,
    tamanho_bytes bigint DEFAULT 0 NOT NULL,
    id integer GENERATED ALWAYS AS IDENTITY NOT NULL,
    execucao_teste_id integer NOT NULL,
    tipo_midia public.tp_tipo_midia NOT NULL,
    esta_expurgado boolean DEFAULT false NOT NULL,
    caminho_armazenamento text NOT NULL,
    conteudo_base64 text,
    CONSTRAINT pk_midias_execucao PRIMARY KEY (id),
    CONSTRAINT fk_midias_execucao_teste FOREIGN KEY (execucao_teste_id) REFERENCES public.tb_execucoes_teste(id) ON DELETE CASCADE,
    CONSTRAINT ck_midias_tamanho_positivo CHECK (tamanho_bytes >= 0)
);

CREATE INDEX idx_midias_execucao_teste_id
    ON public.tb_midias_execucao USING btree (execucao_teste_id);

CREATE INDEX idx_midias_pendentes_expurgo
    ON public.tb_midias_execucao USING btree (expira_em) WHERE (esta_expurgado = false);

CREATE TABLE public.tb_avaliacoes_dod (
    assinado_em timestamp with time zone DEFAULT now() NOT NULL,
    avaliado_por_usuario_id uuid NOT NULL,
    id integer GENERATED ALWAYS AS IDENTITY NOT NULL,
    execucao_teste_id integer NOT NULL,
    decisao_parecer public.tp_decisao_dod NOT NULL,
    hash_assinatura text NOT NULL,
    justificativa_tecnica text NOT NULL,
    assinatura_imagem text,
    termo_aceito boolean DEFAULT true NOT NULL,
    endereco_ip inet,
    CONSTRAINT pk_avaliacoes_dod PRIMARY KEY (id),
    CONSTRAINT fk_avaliacoes_dod_avaliador FOREIGN KEY (avaliado_por_usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE RESTRICT,
    CONSTRAINT fk_avaliacoes_dod_execucao FOREIGN KEY (execucao_teste_id) REFERENCES public.tb_execucoes_teste(id) ON DELETE CASCADE,
    CONSTRAINT ck_avaliacoes_dod_justificativa_minima CHECK (char_length(btrim(justificativa_tecnica)) >= 20),
    CONSTRAINT ck_avaliacoes_dod_termo_aceito CHECK (termo_aceito IS TRUE)
);

CREATE INDEX idx_avaliacoes_dod_avaliador_id
    ON public.tb_avaliacoes_dod USING btree (avaliado_por_usuario_id);

CREATE INDEX idx_avaliacoes_dod_execucao_id
    ON public.tb_avaliacoes_dod USING btree (execucao_teste_id);

CREATE INDEX idx_avaliacoes_dod_execucao_assinado
    ON public.tb_avaliacoes_dod USING btree (execucao_teste_id, assinado_em DESC);

CREATE TABLE public.tb_logs_auditoria (
    id bigint GENERATED ALWAYS AS IDENTITY NOT NULL,
    criado_em timestamp with time zone DEFAULT now() NOT NULL,
    usuario_id uuid,
    endereco_ip inet NOT NULL,
    nome_acao text NOT NULL,
    recurso_afetado text NOT NULL,
    agente_usuario text,
    dados_detalhes_json jsonb,
    CONSTRAINT pk_logs_auditoria PRIMARY KEY (id),
    CONSTRAINT fk_logs_auditoria_usuario FOREIGN KEY (usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE SET NULL
);

CREATE INDEX idx_logs_auditoria_criado_em
    ON public.tb_logs_auditoria USING btree (criado_em DESC);

CREATE INDEX idx_logs_auditoria_detalhes_gin
    ON public.tb_logs_auditoria USING gin (dados_detalhes_json jsonb_path_ops) WHERE (dados_detalhes_json IS NOT NULL);

CREATE INDEX idx_logs_auditoria_usuario_id
    ON public.tb_logs_auditoria USING btree (usuario_id, criado_em DESC) WHERE (usuario_id IS NOT NULL);

CREATE TABLE public.tb_logs_auto_cura (
    criado_em timestamp with time zone DEFAULT now() NOT NULL,
    revisado_por_usuario_id uuid,
    id integer GENERATED ALWAYS AS IDENTITY NOT NULL,
    passo_execucao_id integer NOT NULL,
    status_homologacao public.tp_status_homologacao_cura DEFAULT 'PENDENTE_REVISAO'::public.tp_status_homologacao_cura NOT NULL,
    pontuacao_confianca numeric(4,3) NOT NULL,
    seletor_original text NOT NULL,
    seletor_curado text NOT NULL,
    justificativa_revisao text,
    CONSTRAINT pk_logs_auto_cura PRIMARY KEY (id),
    CONSTRAINT fk_logs_auto_cura_passo_exec FOREIGN KEY (passo_execucao_id) REFERENCES public.tb_passos_execucao(id) ON DELETE CASCADE,
    CONSTRAINT fk_logs_auto_cura_revisor FOREIGN KEY (revisado_por_usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE SET NULL,
    CONSTRAINT ck_logs_auto_cura_confianca CHECK ((pontuacao_confianca >= 0.000) AND (pontuacao_confianca <= 1.000))
);

CREATE INDEX idx_logs_auto_cura_fila_pendente
    ON public.tb_logs_auto_cura USING btree (criado_em DESC) WHERE (status_homologacao = 'PENDENTE_REVISAO'::public.tp_status_homologacao_cura);

CREATE INDEX idx_logs_auto_cura_passo_exec_id
    ON public.tb_logs_auto_cura USING btree (passo_execucao_id);

CREATE INDEX idx_logs_auto_cura_revisor_id
    ON public.tb_logs_auto_cura USING btree (revisado_por_usuario_id);

CREATE TABLE public.tb_tokens_atualizacao (
    expira_em timestamp with time zone NOT NULL,
    substituido_em timestamp with time zone,
    id uuid DEFAULT gen_random_uuid() NOT NULL,
    usuario_id uuid NOT NULL,
    esta_revogado boolean DEFAULT false NOT NULL,
    hash_token text NOT NULL,
    CONSTRAINT pk_tokens_atualizacao PRIMARY KEY (id),
    CONSTRAINT uq_tokens_atualizacao_hash UNIQUE (hash_token),
    CONSTRAINT fk_tokens_atualizacao_usuario FOREIGN KEY (usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE CASCADE,
    CONSTRAINT ck_tokens_hash_sha256 CHECK (char_length(hash_token) = 64)
)
WITH (fillfactor='85');

CREATE INDEX idx_tokens_atualizacao_usuario_ativos
    ON public.tb_tokens_atualizacao USING btree (usuario_id, expira_em) WHERE (esta_revogado = false);

-- -----------------------------------------------------------------------------
-- 5. Funções e Triggers
-- -----------------------------------------------------------------------------
CREATE FUNCTION public.fn_homologar_dod_qa() RETURNS trigger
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
        RAISE EXCEPTION 'Violação de RBAC (RN12): Apenas usuários com perfil QA ou ADMIN podem homologar ou assinar documentos de DoD.'
            USING ERRCODE = 'insufficient_privilege';
    END IF;

    UPDATE public.tb_execucoes_teste
       SET status_dod = CASE
                            WHEN NEW.decisao_parecer = 'APROVADO_POR_QA' THEN 'APROVADO_POR_QA'::public.tp_status_dod
                            ELSE 'REPROVADO_POR_QA'::public.tp_status_dod
                        END
     WHERE id = NEW.execucao_teste_id;

    RETURN NEW;
END;
$$;

CREATE FUNCTION public.fn_sincronizar_metricas_execucao() RETURNS trigger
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
        COUNT(*) FILTER (WHERE pe.status_passo = 'APROVADO')::SMALLINT,
        COUNT(*) FILTER (WHERE pe.status_passo = 'FALHO')::SMALLINT,
        COUNT(*) FILTER (WHERE pe.status_passo = 'APROVADO_COM_CURA')::SMALLINT,
        COUNT(*) FILTER (WHERE pe.status_passo = 'IGNORADO')::SMALLINT,
        COUNT(*) FILTER (WHERE pe.status_passo = 'FALHO' AND COALESCE(pt.eh_criterio_critico_dod, TRUE) = TRUE)::SMALLINT,
        COUNT(*) FILTER (WHERE pe.status_passo IN ('PENDENTE', 'EXECUTANDO'))::SMALLINT
    INTO
        v_aprovados, v_falhos, v_curados, v_ignorados, v_falhas_criticas, v_pendentes
    FROM public.tb_passos_execucao pe
    LEFT JOIN public.tb_passos_teste pt ON pt.id = pe.passo_teste_id
    WHERE pe.execucao_teste_id = NEW.execucao_teste_id;

    IF v_pendentes > 0 THEN
        v_novo_status := 'EXECUTANDO';
        v_novo_dod    := 'PENDENTE';
    ELSIF v_falhas_criticas > 0 THEN
        v_novo_status := 'FALHO';
        v_novo_dod    := 'IMPEDITIVO_BLOCKER';
    ELSIF v_falhos > 0 OR v_curados > 0 THEN
        v_novo_status := 'APROVADO';
        v_novo_dod    := 'AVISO_DOD';
    ELSE
        v_novo_status := 'APROVADO';
        v_novo_dod    := 'APROVADO';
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

CREATE TRIGGER trg_homologar_dod_qa
    BEFORE INSERT ON public.tb_avaliacoes_dod
    FOR EACH ROW EXECUTE FUNCTION public.fn_homologar_dod_qa();

CREATE TRIGGER trg_sincronizar_metricas_execucao
    AFTER INSERT OR UPDATE OF status_passo ON public.tb_passos_execucao
    FOR EACH ROW EXECUTE FUNCTION public.fn_sincronizar_metricas_execucao();

-- -----------------------------------------------------------------------------
-- 6. Dados Iniciais (Seeds compatíveis com a API)
-- -----------------------------------------------------------------------------

-- 6.1 Perfis de Acesso
INSERT INTO public.tb_perfis (id, nome, descricao) OVERRIDING SYSTEM VALUE VALUES
(1, 'DEV',   'Desenvolvedor: submissão de diffs, disparos manuais e visualização de RCA'),
(2, 'QA',    'Analista de Qualidade: governança de suítes, DoD e homologação de Self-Healing'),
(3, 'ADMIN', 'Administrador: controle de usuários, repositórios e infraestrutura')
ON CONFLICT (id) DO UPDATE
SET nome = EXCLUDED.nome, descricao = EXCLUDED.descricao;

SELECT setval(pg_get_serial_sequence('public.tb_perfis', 'id'), COALESCE((SELECT MAX(id) FROM public.tb_perfis), 1), true);

-- 6.2 Empresas Iniciais
INSERT INTO public.tb_empresas (id, nome, codigo, criado_em) OVERRIDING SYSTEM VALUE VALUES
(1, 'Alfa Soluções',   'ALFA_SOLUCOES',   TIMESTAMPTZ '2026-01-01 00:00:00+00'),
(2, 'Beta Sistemas',   'BETA_SISTEMAS',   TIMESTAMPTZ '2026-01-01 00:00:00+00'),
(3, 'Gama Tecnologia', 'GAMA_TECNOLOGIA', TIMESTAMPTZ '2026-01-01 00:00:00+00')
ON CONFLICT (id) DO UPDATE
SET nome = EXCLUDED.nome, codigo = EXCLUDED.codigo;

SELECT setval(pg_get_serial_sequence('public.tb_empresas', 'id'), COALESCE((SELECT MAX(id) FROM public.tb_empresas), 1), true);

-- 6.3 Usuários (hash SHA-256 em bytea idêntico ao CriptografiaUsuario.CriptografarSenha)
INSERT INTO public.tb_usuarios (id, nome, email, hash_senha, esta_ativo, perfil_id, criado_em) VALUES
('a8f5d4e2-a902-4300-b026-3a3ef707f82b', 'Luis',            'luis@email.com',            public.digest('123456', 'sha256'),        true, 3, '2026-11-06 12:31:52.351653+00'),
('2e7b1e4c-36a1-43dc-9e68-30860fb1b1f8', 'Carlos Henrique', 'carlos.henrique@email.com', public.digest('Carlos@123456', 'sha256'), true, 1, '2026-11-06 12:51:09.600143+00'),
('9b841b46-8815-4170-bdb1-7131a93109f2', 'Guliguli',        'gu@email.com',              public.digest('123456', 'sha256'),        true, 3, '2026-11-09 13:37:44.996756+00'),
('d6e0e834-af7d-4812-8e45-e64efec084ce', 'João Silva',      'joao.silva@email.com',      public.digest('Senha@123', 'sha256'),     true, 3, '2026-11-09 13:40:58.570296+00')
ON CONFLICT (id) DO UPDATE
SET nome = EXCLUDED.nome,
    email = EXCLUDED.email,
    hash_senha = EXCLUDED.hash_senha,
    esta_ativo = EXCLUDED.esta_ativo,
    perfil_id = EXCLUDED.perfil_id;

-- 6.4 Projetos
INSERT INTO public.tb_projetos (id, criado_em, nome, url_alvo, url_swagger, empresa_id, ativo) OVERRIDING SYSTEM VALUE VALUES
(1, '2026-11-05 13:23:51.208152+00', 'Projeto Principal',  'https://exemplo.com',         'https://exemplo.com/swagger',         1, true),
(2, '2026-11-09 13:43:45.358147+00', 'Projeto Teste',      'https://exemplo.com',         'https://exemplo.com/swagger',         1, true),
(3, '2026-11-09 13:44:34.582324+00', 'Sistema de Gestão',  'https://gestao.exemplo.com',  'https://gestao.exemplo.com/swagger',  2, true)
ON CONFLICT (id) DO UPDATE
SET nome = EXCLUDED.nome,
    url_alvo = EXCLUDED.url_alvo,
    url_swagger = EXCLUDED.url_swagger,
    empresa_id = EXCLUDED.empresa_id,
    ativo = EXCLUDED.ativo;

SELECT setval(pg_get_serial_sequence('public.tb_projetos', 'id'), COALESCE((SELECT MAX(id) FROM public.tb_projetos), 1), true);

-- 6.5 Vínculo Projeto <-> Usuário (1 projeto por usuário)
INSERT INTO public.tb_projetos_usuarios (projeto_id, usuario_id, atribuido_em) VALUES
(2, 'a8f5d4e2-a902-4300-b026-3a3ef707f82b', '2026-11-09 13:43:45.431003+00'),
(2, '2e7b1e4c-36a1-43dc-9e68-30860fb1b1f8', '2026-11-09 13:44:34.611393+00'),
(3, '9b841b46-8815-4170-bdb1-7131a93109f2', '2026-11-09 13:44:34.611393+00'),
(3, 'd6e0e834-af7d-4812-8e45-e64efec084ce', '2026-11-09 13:44:34.611393+00')
ON CONFLICT (usuario_id) DO NOTHING;

-- 6.6 Plano de Teste Inicial
INSERT INTO public.tb_planos_teste (id, criado_em, projeto_id, titulo, url_alvo, modelo_ia_utilizado, prompt_origem) OVERRIDING SYSTEM VALUE VALUES
(1, '2026-11-11 13:22:28.441085+00', 2, 'TESTE PROMAQUIS', 'https://meuapp.com', 'gemini', 'Roteiro inicial de verificação')
ON CONFLICT (id) DO UPDATE
SET titulo = EXCLUDED.titulo,
    url_alvo = EXCLUDED.url_alvo,
    modelo_ia_utilizado = EXCLUDED.modelo_ia_utilizado,
    prompt_origem = EXCLUDED.prompt_origem;

SELECT setval(pg_get_serial_sequence('public.tb_planos_teste', 'id'), COALESCE((SELECT MAX(id) FROM public.tb_planos_teste), 1), true);
