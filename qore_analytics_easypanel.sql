--
-- PostgreSQL database dump
--


-- Dumped from database version 17.11 (Debian 17.11-1.pgdg13+2)
-- Dumped by pg_dump version 17.11 (Debian 17.11-1.pgdg13+2)

SET statement_timeout = 0;
SET lock_timeout = 0;
SET idle_in_transaction_session_timeout = 0;
SET transaction_timeout = 0;
SET client_encoding = 'UTF8';
SET standard_conforming_strings = on;
SELECT pg_catalog.set_config('search_path', '', false);
SET check_function_bodies = false;
SET xmloption = content;
SET client_min_messages = warning;
SET row_security = off;

ALTER TABLE IF EXISTS ONLY public.tb_usuarios DROP CONSTRAINT IF EXISTS fk_usuarios_perfil;
ALTER TABLE IF EXISTS ONLY public.tb_tokens_atualizacao DROP CONSTRAINT IF EXISTS fk_tokens_atualizacao_usuario;
ALTER TABLE IF EXISTS ONLY public.tb_repositorios_git DROP CONSTRAINT IF EXISTS fk_repositorios_git_projeto;
ALTER TABLE IF EXISTS ONLY public.tb_projetos_usuarios DROP CONSTRAINT IF EXISTS fk_projetos_usuarios_usuario;
ALTER TABLE IF EXISTS ONLY public.tb_projetos_usuarios DROP CONSTRAINT IF EXISTS fk_projetos_usuarios_projeto;
ALTER TABLE IF EXISTS ONLY public.tb_planos_teste DROP CONSTRAINT IF EXISTS fk_planos_teste_projeto;
ALTER TABLE IF EXISTS ONLY public.tb_passos_teste DROP CONSTRAINT IF EXISTS fk_passos_teste_plano;
ALTER TABLE IF EXISTS ONLY public.tb_passos_execucao DROP CONSTRAINT IF EXISTS fk_passos_execucao_passo;
ALTER TABLE IF EXISTS ONLY public.tb_passos_execucao DROP CONSTRAINT IF EXISTS fk_passos_execucao_execucao;
ALTER TABLE IF EXISTS ONLY public.tb_midias_execucao DROP CONSTRAINT IF EXISTS fk_midias_execucao_teste;
ALTER TABLE IF EXISTS ONLY public.tb_mapeamentos_dependencia DROP CONSTRAINT IF EXISTS fk_mapeamentos_dep_projeto;
ALTER TABLE IF EXISTS ONLY public.tb_mapeamentos_dependencia DROP CONSTRAINT IF EXISTS fk_mapeamentos_dep_plano_teste;
ALTER TABLE IF EXISTS ONLY public.tb_logs_auto_cura DROP CONSTRAINT IF EXISTS fk_logs_auto_cura_revisor;
ALTER TABLE IF EXISTS ONLY public.tb_logs_auto_cura DROP CONSTRAINT IF EXISTS fk_logs_auto_cura_passo_exec;
ALTER TABLE IF EXISTS ONLY public.tb_logs_auditoria DROP CONSTRAINT IF EXISTS fk_logs_auditoria_usuario;
ALTER TABLE IF EXISTS ONLY public.tb_execucoes_teste DROP CONSTRAINT IF EXISTS fk_execucoes_teste_plano;
ALTER TABLE IF EXISTS ONLY public.tb_execucoes_teste DROP CONSTRAINT IF EXISTS fk_execucoes_teste_commit;
ALTER TABLE IF EXISTS ONLY public.tb_commits_git DROP CONSTRAINT IF EXISTS fk_commits_git_repositorio;
ALTER TABLE IF EXISTS ONLY public.tb_avaliacoes_dod DROP CONSTRAINT IF EXISTS fk_avaliacoes_dod_execucao;
ALTER TABLE IF EXISTS ONLY public.tb_avaliacoes_dod DROP CONSTRAINT IF EXISTS fk_avaliacoes_dod_avaliador;
DROP TRIGGER IF EXISTS trg_sincronizar_metricas_execucao ON public.tb_passos_execucao;
DROP TRIGGER IF EXISTS trg_homologar_dod_qa ON public.tb_avaliacoes_dod;
DROP INDEX IF EXISTS public.idx_usuarios_perfil_id;
DROP INDEX IF EXISTS public.idx_tokens_atualizacao_usuario_ativos;
DROP INDEX IF EXISTS public.idx_repositorios_git_projeto_id;
DROP INDEX IF EXISTS public.idx_projetos_usuarios_usuario_id;
DROP INDEX IF EXISTS public.idx_planos_teste_projeto_id;
DROP INDEX IF EXISTS public.idx_passos_execucao_sync_rca;
DROP INDEX IF EXISTS public.idx_passos_execucao_passo_teste_id;
DROP INDEX IF EXISTS public.idx_midias_pendentes_expurgo;
DROP INDEX IF EXISTS public.idx_midias_execucao_teste_id;
DROP INDEX IF EXISTS public.idx_mapeamentos_dep_projeto_camada;
DROP INDEX IF EXISTS public.idx_mapeamentos_dep_plano_teste_id;
DROP INDEX IF EXISTS public.idx_logs_auto_cura_revisor_id;
DROP INDEX IF EXISTS public.idx_logs_auto_cura_passo_exec_id;
DROP INDEX IF EXISTS public.idx_logs_auto_cura_fila_pendente;
DROP INDEX IF EXISTS public.idx_logs_auditoria_usuario_id;
DROP INDEX IF EXISTS public.idx_logs_auditoria_detalhes_gin;
DROP INDEX IF EXISTS public.idx_logs_auditoria_criado_em;
DROP INDEX IF EXISTS public.idx_execucoes_teste_plano_id;
DROP INDEX IF EXISTS public.idx_execucoes_teste_dashboard;
DROP INDEX IF EXISTS public.idx_execucoes_teste_commit_id;
DROP INDEX IF EXISTS public.idx_commits_git_repositorio_data;
DROP INDEX IF EXISTS public.idx_commits_git_hash;
DROP INDEX IF EXISTS public.idx_avaliacoes_dod_execucao_id;
DROP INDEX IF EXISTS public.idx_avaliacoes_dod_avaliador_id;
ALTER TABLE IF EXISTS ONLY public.tb_usuarios DROP CONSTRAINT IF EXISTS uq_usuarios_email;
ALTER TABLE IF EXISTS ONLY public.tb_tokens_atualizacao DROP CONSTRAINT IF EXISTS uq_tokens_atualizacao_hash;
ALTER TABLE IF EXISTS ONLY public.tb_perfis DROP CONSTRAINT IF EXISTS uq_perfis_nome;
ALTER TABLE IF EXISTS ONLY public.tb_passos_teste DROP CONSTRAINT IF EXISTS uq_passos_teste_ordem;
ALTER TABLE IF EXISTS ONLY public.tb_usuarios DROP CONSTRAINT IF EXISTS pk_usuarios;
ALTER TABLE IF EXISTS ONLY public.tb_tokens_atualizacao DROP CONSTRAINT IF EXISTS pk_tokens_atualizacao;
ALTER TABLE IF EXISTS ONLY public.tb_repositorios_git DROP CONSTRAINT IF EXISTS pk_repositorios_git;
ALTER TABLE IF EXISTS ONLY public.tb_projetos_usuarios DROP CONSTRAINT IF EXISTS pk_projetos_usuarios;
ALTER TABLE IF EXISTS ONLY public.tb_projetos DROP CONSTRAINT IF EXISTS pk_projetos;
ALTER TABLE IF EXISTS ONLY public.tb_planos_teste DROP CONSTRAINT IF EXISTS pk_planos_teste;
ALTER TABLE IF EXISTS ONLY public.tb_perfis DROP CONSTRAINT IF EXISTS pk_perfis;
ALTER TABLE IF EXISTS ONLY public.tb_passos_teste DROP CONSTRAINT IF EXISTS pk_passos_teste;
ALTER TABLE IF EXISTS ONLY public.tb_passos_execucao DROP CONSTRAINT IF EXISTS pk_passos_execucao;
ALTER TABLE IF EXISTS ONLY public.tb_midias_execucao DROP CONSTRAINT IF EXISTS pk_midias_execucao;
ALTER TABLE IF EXISTS ONLY public.tb_mapeamentos_dependencia DROP CONSTRAINT IF EXISTS pk_mapeamentos_dependencia;
ALTER TABLE IF EXISTS ONLY public.tb_logs_auto_cura DROP CONSTRAINT IF EXISTS pk_logs_auto_cura;
ALTER TABLE IF EXISTS ONLY public.tb_logs_auditoria DROP CONSTRAINT IF EXISTS pk_logs_auditoria;
ALTER TABLE IF EXISTS ONLY public.tb_execucoes_teste DROP CONSTRAINT IF EXISTS pk_execucoes_teste;
ALTER TABLE IF EXISTS ONLY public.tb_commits_git DROP CONSTRAINT IF EXISTS pk_commits_git;
ALTER TABLE IF EXISTS ONLY public.tb_avaliacoes_dod DROP CONSTRAINT IF EXISTS pk_avaliacoes_dod;
DROP TABLE IF EXISTS public.tb_usuarios;
DROP TABLE IF EXISTS public.tb_tokens_atualizacao;
DROP TABLE IF EXISTS public.tb_repositorios_git;
DROP TABLE IF EXISTS public.tb_projetos_usuarios;
DROP TABLE IF EXISTS public.tb_projetos;
DROP TABLE IF EXISTS public.tb_planos_teste;
DROP TABLE IF EXISTS public.tb_perfis;
DROP TABLE IF EXISTS public.tb_passos_teste;
DROP TABLE IF EXISTS public.tb_passos_execucao;
DROP TABLE IF EXISTS public.tb_midias_execucao;
DROP TABLE IF EXISTS public.tb_mapeamentos_dependencia;
DROP TABLE IF EXISTS public.tb_logs_auto_cura;
DROP TABLE IF EXISTS public.tb_logs_auditoria;
DROP TABLE IF EXISTS public.tb_execucoes_teste;
DROP TABLE IF EXISTS public.tb_commits_git;
DROP TABLE IF EXISTS public.tb_avaliacoes_dod;
DROP FUNCTION IF EXISTS public.fn_sincronizar_metricas_execucao();
DROP FUNCTION IF EXISTS public.fn_homologar_dod_qa();
DROP TYPE IF EXISTS public.tp_tipo_teste;
DROP TYPE IF EXISTS public.tp_tipo_midia;
DROP TYPE IF EXISTS public.tp_tipo_alteracao_git;
DROP TYPE IF EXISTS public.tp_status_passo;
DROP TYPE IF EXISTS public.tp_status_homologacao_cura;
DROP TYPE IF EXISTS public.tp_status_execucao;
DROP TYPE IF EXISTS public.tp_status_dod;
DROP TYPE IF EXISTS public.tp_perfil_usuario;
DROP TYPE IF EXISTS public.tp_decisao_dod;
DROP TYPE IF EXISTS public.tp_camada_arquitetural;
DROP EXTENSION IF EXISTS pgcrypto;
--
-- Name: pgcrypto; Type: EXTENSION; Schema: -; Owner: -
--

CREATE EXTENSION IF NOT EXISTS pgcrypto WITH SCHEMA public;


--
-- Name: EXTENSION pgcrypto; Type: COMMENT; Schema: -; Owner: -
--

COMMENT ON EXTENSION pgcrypto IS 'cryptographic functions';


--
-- Name: tp_camada_arquitetural; Type: TYPE; Schema: public; Owner: -
--

CREATE TYPE public.tp_camada_arquitetural AS ENUM (
    'FRONTEND',
    'BACKEND',
    'INFRA'
);


--
-- Name: tp_decisao_dod; Type: TYPE; Schema: public; Owner: -
--

CREATE TYPE public.tp_decisao_dod AS ENUM (
    'APROVADO_POR_QA',
    'REPROVADO_POR_QA'
);


--
-- Name: tp_perfil_usuario; Type: TYPE; Schema: public; Owner: -
--

CREATE TYPE public.tp_perfil_usuario AS ENUM (
    'DEV',
    'QA',
    'ADMIN'
);


--
-- Name: tp_status_dod; Type: TYPE; Schema: public; Owner: -
--

CREATE TYPE public.tp_status_dod AS ENUM (
    'PENDENTE',
    'APROVADO',
    'AVISO_DOD',
    'IMPEDITIVO_BLOCKER',
    'APROVADO_POR_QA',
    'REPROVADO_POR_QA'
);


--
-- Name: tp_status_execucao; Type: TYPE; Schema: public; Owner: -
--

CREATE TYPE public.tp_status_execucao AS ENUM (
    'PENDENTE',
    'EXECUTANDO',
    'APROVADO',
    'FALHO',
    'ABORTADO_TIMEOUT',
    'ISENTO_NAO_CODIGO'
);


--
-- Name: tp_status_homologacao_cura; Type: TYPE; Schema: public; Owner: -
--

CREATE TYPE public.tp_status_homologacao_cura AS ENUM (
    'PENDENTE_REVISAO',
    'APROVADO',
    'REJEITADO'
);


--
-- Name: tp_status_passo; Type: TYPE; Schema: public; Owner: -
--

CREATE TYPE public.tp_status_passo AS ENUM (
    'PENDENTE',
    'EXECUTANDO',
    'APROVADO',
    'FALHO',
    'APROVADO_COM_CURA',
    'IGNORADO'
);


--
-- Name: tp_tipo_alteracao_git; Type: TYPE; Schema: public; Owner: -
--

CREATE TYPE public.tp_tipo_alteracao_git AS ENUM (
    'ADICIONADO',
    'MODIFICADO',
    'REMOVIDO',
    'RENOMEADO'
);


--
-- Name: tp_tipo_midia; Type: TYPE; Schema: public; Owner: -
--

CREATE TYPE public.tp_tipo_midia AS ENUM (
    'VIDEO_WEBM',
    'RASTRO_PLAYWRIGHT',
    'IMAGEM'
);


--
-- Name: tp_tipo_teste; Type: TYPE; Schema: public; Owner: -
--

CREATE TYPE public.tp_tipo_teste AS ENUM (
    'FUNCIONAL',
    'REGRESSAO',
    'NEGATIVO',
    'BORDA',
    'SEGURANCA'
);


--
-- Name: fn_homologar_dod_qa(); Type: FUNCTION; Schema: public; Owner: -
--

CREATE FUNCTION public.fn_homologar_dod_qa() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
DECLARE
    v_tem_permissao BOOLEAN;
BEGIN
    SELECT EXISTS (
        SELECT 1
          FROM tb_usuarios u
          JOIN tb_perfis p ON p.id = u.perfil_id
         WHERE u.id = NEW.avaliado_por_usuario_id
           AND p.nome IN ('QA', 'ADMIN')
    ) INTO v_tem_permissao;

    IF NOT v_tem_permissao THEN
        RAISE EXCEPTION 'Viola??o de RBAC (RN12): Apenas usu?rios com perfil QA ou ADMIN podem homologar exce??es de DoD.'
            USING ERRCODE = 'insufficient_privilege';
    END IF;

    UPDATE tb_execucoes_teste
       SET status_dod = CASE
                            WHEN NEW.decisao_parecer = 'APROVADO_POR_QA' THEN 'APROVADO_POR_QA'::tp_status_dod
                            ELSE 'REPROVADO_POR_QA'::tp_status_dod
                        END
     WHERE id = NEW.execucao_teste_id;

    RETURN NEW;
END;
$$;


--
-- Name: fn_sincronizar_metricas_execucao(); Type: FUNCTION; Schema: public; Owner: -
--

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
    v_novo_status     tp_status_execucao;
    v_novo_dod        tp_status_dod;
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
    FROM tb_passos_execucao pe
    LEFT JOIN tb_passos_teste pt ON pt.id = pe.passo_teste_id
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
    UPDATE tb_execucoes_teste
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


SET default_tablespace = '';

SET default_table_access_method = heap;

--
-- Name: tb_avaliacoes_dod; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_avaliacoes_dod (
    assinado_em timestamp with time zone DEFAULT now() NOT NULL,
    avaliado_por_usuario_id uuid NOT NULL,
    id integer NOT NULL,
    execucao_teste_id integer NOT NULL,
    decisao_parecer public.tp_decisao_dod NOT NULL,
    hash_assinatura text NOT NULL,
    justificativa_tecnica text NOT NULL,
    CONSTRAINT ck_avaliacoes_dod_justificativa_minima CHECK ((char_length(TRIM(BOTH FROM justificativa_tecnica)) >= 20))
);


--
-- Name: tb_avaliacoes_dod_id_seq; Type: SEQUENCE; Schema: public; Owner: -
--

ALTER TABLE public.tb_avaliacoes_dod ALTER COLUMN id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME public.tb_avaliacoes_dod_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- Name: tb_commits_git; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_commits_git (
    data_commit timestamp with time zone DEFAULT now() NOT NULL,
    id integer NOT NULL,
    repositorio_id integer NOT NULL,
    hash_commit text NOT NULL,
    nome_branch text NOT NULL,
    nome_autor text NOT NULL,
    mensagem text NOT NULL,
    CONSTRAINT ck_commits_git_hash_tamanho CHECK (((char_length(hash_commit) >= 7) AND (char_length(hash_commit) <= 64)))
);


--
-- Name: tb_commits_git_id_seq; Type: SEQUENCE; Schema: public; Owner: -
--

ALTER TABLE public.tb_commits_git ALTER COLUMN id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME public.tb_commits_git_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- Name: tb_execucoes_teste; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_execucoes_teste (
    iniciado_em timestamp with time zone DEFAULT now() NOT NULL,
    finalizado_em timestamp with time zone,
    id integer NOT NULL,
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
    CONSTRAINT ck_execucoes_contadores_positivos CHECK (((passos_aprovados >= 0) AND (passos_falhos >= 0) AND (passos_auto_curados >= 0) AND (passos_ignorados >= 0)))
)
WITH (fillfactor='85');


--
-- Name: tb_execucoes_teste_id_seq; Type: SEQUENCE; Schema: public; Owner: -
--

ALTER TABLE public.tb_execucoes_teste ALTER COLUMN id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME public.tb_execucoes_teste_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- Name: tb_logs_auditoria; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_logs_auditoria (
    id bigint NOT NULL,
    criado_em timestamp with time zone DEFAULT now() NOT NULL,
    usuario_id uuid,
    endereco_ip inet NOT NULL,
    nome_acao text NOT NULL,
    recurso_afetado text NOT NULL,
    agente_usuario text,
    dados_detalhes_json jsonb
);


--
-- Name: tb_logs_auditoria_id_seq; Type: SEQUENCE; Schema: public; Owner: -
--

ALTER TABLE public.tb_logs_auditoria ALTER COLUMN id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME public.tb_logs_auditoria_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- Name: tb_logs_auto_cura; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_logs_auto_cura (
    criado_em timestamp with time zone DEFAULT now() NOT NULL,
    revisado_por_usuario_id uuid,
    id integer NOT NULL,
    passo_execucao_id integer NOT NULL,
    status_homologacao public.tp_status_homologacao_cura DEFAULT 'PENDENTE_REVISAO'::public.tp_status_homologacao_cura NOT NULL,
    pontuacao_confianca numeric(4,3) NOT NULL,
    seletor_original text NOT NULL,
    seletor_curado text NOT NULL,
    justificativa_revisao text,
    CONSTRAINT ck_logs_auto_cura_confianca CHECK (((pontuacao_confianca >= 0.000) AND (pontuacao_confianca <= 1.000)))
);


--
-- Name: tb_logs_auto_cura_id_seq; Type: SEQUENCE; Schema: public; Owner: -
--

ALTER TABLE public.tb_logs_auto_cura ALTER COLUMN id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME public.tb_logs_auto_cura_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- Name: tb_mapeamentos_dependencia; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_mapeamentos_dependencia (
    id integer NOT NULL,
    projeto_id integer NOT NULL,
    plano_teste_id integer NOT NULL,
    tipo_camada public.tp_camada_arquitetural DEFAULT 'FRONTEND'::public.tp_camada_arquitetural NOT NULL,
    padrao_arquivo_origem text NOT NULL
);


--
-- Name: tb_mapeamentos_dependencia_id_seq; Type: SEQUENCE; Schema: public; Owner: -
--

ALTER TABLE public.tb_mapeamentos_dependencia ALTER COLUMN id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME public.tb_mapeamentos_dependencia_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- Name: tb_midias_execucao; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_midias_execucao (
    expira_em timestamp with time zone NOT NULL,
    tamanho_bytes bigint DEFAULT 0 NOT NULL,
    id integer NOT NULL,
    execucao_teste_id integer NOT NULL,
    tipo_midia public.tp_tipo_midia NOT NULL,
    esta_expurgado boolean DEFAULT false NOT NULL,
    caminho_armazenamento text NOT NULL,
    CONSTRAINT ck_midias_tamanho_positivo CHECK ((tamanho_bytes >= 0))
);


--
-- Name: tb_midias_execucao_id_seq; Type: SEQUENCE; Schema: public; Owner: -
--

ALTER TABLE public.tb_midias_execucao ALTER COLUMN id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME public.tb_midias_execucao_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- Name: tb_passos_execucao; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_passos_execucao (
    id integer NOT NULL,
    execucao_teste_id integer NOT NULL,
    passo_teste_id integer,
    duracao_ms integer DEFAULT 0 NOT NULL,
    timestamp_relativo_ms integer DEFAULT 0 NOT NULL,
    status_passo public.tp_status_passo DEFAULT 'PENDENTE'::public.tp_status_passo NOT NULL,
    numero_passo smallint NOT NULL,
    caminho_captura_tela text,
    detalhes_erro text,
    CONSTRAINT ck_passos_execucao_tempos_positivos CHECK (((duracao_ms >= 0) AND (timestamp_relativo_ms >= 0)))
)
WITH (fillfactor='85');


--
-- Name: tb_passos_execucao_id_seq; Type: SEQUENCE; Schema: public; Owner: -
--

ALTER TABLE public.tb_passos_execucao ALTER COLUMN id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME public.tb_passos_execucao_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- Name: tb_passos_teste; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_passos_teste (
    id integer NOT NULL,
    plano_teste_id integer NOT NULL,
    tipo_teste public.tp_tipo_teste DEFAULT 'FUNCIONAL'::public.tp_tipo_teste NOT NULL,
    numero_passo smallint NOT NULL,
    eh_seletor_estrito boolean DEFAULT false NOT NULL,
    eh_criterio_critico_dod boolean DEFAULT true NOT NULL,
    codigo_identificador text,
    titulo_passo text NOT NULL,
    acao_execucao text NOT NULL,
    resultado_esperado text,
    CONSTRAINT ck_passos_teste_numero_positivo CHECK ((numero_passo > 0))
);


--
-- Name: tb_passos_teste_id_seq; Type: SEQUENCE; Schema: public; Owner: -
--

ALTER TABLE public.tb_passos_teste ALTER COLUMN id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME public.tb_passos_teste_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- Name: tb_perfis; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_perfis (
    id smallint NOT NULL,
    nome public.tp_perfil_usuario NOT NULL,
    descricao text NOT NULL
);


--
-- Name: tb_perfis_id_seq; Type: SEQUENCE; Schema: public; Owner: -
--

ALTER TABLE public.tb_perfis ALTER COLUMN id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME public.tb_perfis_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- Name: tb_planos_teste; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_planos_teste (
    criado_em timestamp with time zone DEFAULT now() NOT NULL,
    id integer NOT NULL,
    projeto_id integer NOT NULL,
    titulo text NOT NULL,
    url_alvo text NOT NULL,
    modelo_ia_utilizado text,
    prompt_origem text,
    CONSTRAINT ck_planos_teste_titulo_tamanho CHECK (((char_length(TRIM(BOTH FROM titulo)) >= 3) AND (char_length(TRIM(BOTH FROM titulo)) <= 200)))
);


--
-- Name: tb_planos_teste_id_seq; Type: SEQUENCE; Schema: public; Owner: -
--

ALTER TABLE public.tb_planos_teste ALTER COLUMN id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME public.tb_planos_teste_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- Name: tb_projetos; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_projetos (
    criado_em timestamp with time zone DEFAULT now() NOT NULL,
    id integer NOT NULL,
    nome text NOT NULL,
    url_alvo text NOT NULL,
    url_swagger text,
    CONSTRAINT ck_projetos_nome_tamanho CHECK (((char_length(TRIM(BOTH FROM nome)) >= 2) AND (char_length(TRIM(BOTH FROM nome)) <= 150))),
    CONSTRAINT ck_projetos_url_alvo_tamanho CHECK ((char_length(url_alvo) <= 300))
);


--
-- Name: tb_projetos_id_seq; Type: SEQUENCE; Schema: public; Owner: -
--

ALTER TABLE public.tb_projetos ALTER COLUMN id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME public.tb_projetos_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- Name: tb_projetos_usuarios; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_projetos_usuarios (
    atribuido_em timestamp with time zone DEFAULT now() NOT NULL,
    projeto_id integer NOT NULL,
    usuario_id uuid NOT NULL
);


--
-- Name: tb_repositorios_git; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_repositorios_git (
    id integer NOT NULL,
    projeto_id integer NOT NULL,
    esta_ativo boolean DEFAULT true NOT NULL,
    url_repositorio text NOT NULL,
    segredo_webhook_criptografado text NOT NULL,
    branch_padrao text DEFAULT 'main'::text NOT NULL,
    CONSTRAINT ck_repositorios_branch_tamanho CHECK ((char_length(branch_padrao) <= 100)),
    CONSTRAINT ck_repositorios_url_tamanho CHECK ((char_length(url_repositorio) <= 255))
);


--
-- Name: tb_repositorios_git_id_seq; Type: SEQUENCE; Schema: public; Owner: -
--

ALTER TABLE public.tb_repositorios_git ALTER COLUMN id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME public.tb_repositorios_git_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- Name: tb_tokens_atualizacao; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_tokens_atualizacao (
    expira_em timestamp with time zone NOT NULL,
    substituido_em timestamp with time zone,
    id uuid DEFAULT gen_random_uuid() NOT NULL,
    usuario_id uuid NOT NULL,
    esta_revogado boolean DEFAULT false NOT NULL,
    hash_token text NOT NULL,
    CONSTRAINT ck_tokens_hash_sha256 CHECK ((char_length(hash_token) = 64))
)
WITH (fillfactor='85');


--
-- Name: tb_usuarios; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.tb_usuarios (
    criado_em timestamp with time zone DEFAULT now() NOT NULL,
    id uuid DEFAULT gen_random_uuid() NOT NULL,
    esta_ativo boolean DEFAULT true NOT NULL,
    nome text NOT NULL,
    email text NOT NULL,
    hash_senha bytea NOT NULL,
    perfil_id smallint DEFAULT 1 NOT NULL,
    CONSTRAINT ck_usuarios_email_minusculo CHECK (((email = lower(email)) AND ((char_length(email) >= 5) AND (char_length(email) <= 150)))),
    CONSTRAINT ck_usuarios_nome_tamanho CHECK (((char_length(TRIM(BOTH FROM nome)) >= 2) AND (char_length(TRIM(BOTH FROM nome)) <= 120)))
)
WITH (fillfactor='90');


--
-- Name: tb_avaliacoes_dod pk_avaliacoes_dod; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_avaliacoes_dod
    ADD CONSTRAINT pk_avaliacoes_dod PRIMARY KEY (id);


--
-- Name: tb_commits_git pk_commits_git; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_commits_git
    ADD CONSTRAINT pk_commits_git PRIMARY KEY (id);


--
-- Name: tb_execucoes_teste pk_execucoes_teste; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_execucoes_teste
    ADD CONSTRAINT pk_execucoes_teste PRIMARY KEY (id);


--
-- Name: tb_logs_auditoria pk_logs_auditoria; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_logs_auditoria
    ADD CONSTRAINT pk_logs_auditoria PRIMARY KEY (id);


--
-- Name: tb_logs_auto_cura pk_logs_auto_cura; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_logs_auto_cura
    ADD CONSTRAINT pk_logs_auto_cura PRIMARY KEY (id);


--
-- Name: tb_mapeamentos_dependencia pk_mapeamentos_dependencia; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_mapeamentos_dependencia
    ADD CONSTRAINT pk_mapeamentos_dependencia PRIMARY KEY (id);


--
-- Name: tb_midias_execucao pk_midias_execucao; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_midias_execucao
    ADD CONSTRAINT pk_midias_execucao PRIMARY KEY (id);


--
-- Name: tb_passos_execucao pk_passos_execucao; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_passos_execucao
    ADD CONSTRAINT pk_passos_execucao PRIMARY KEY (id);


--
-- Name: tb_passos_teste pk_passos_teste; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_passos_teste
    ADD CONSTRAINT pk_passos_teste PRIMARY KEY (id);


--
-- Name: tb_perfis pk_perfis; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_perfis
    ADD CONSTRAINT pk_perfis PRIMARY KEY (id);


--
-- Name: tb_planos_teste pk_planos_teste; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_planos_teste
    ADD CONSTRAINT pk_planos_teste PRIMARY KEY (id);


--
-- Name: tb_projetos pk_projetos; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_projetos
    ADD CONSTRAINT pk_projetos PRIMARY KEY (id);


--
-- Name: tb_projetos_usuarios pk_projetos_usuarios; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_projetos_usuarios
    ADD CONSTRAINT pk_projetos_usuarios PRIMARY KEY (projeto_id, usuario_id);


--
-- Name: tb_repositorios_git pk_repositorios_git; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_repositorios_git
    ADD CONSTRAINT pk_repositorios_git PRIMARY KEY (id);


--
-- Name: tb_tokens_atualizacao pk_tokens_atualizacao; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_tokens_atualizacao
    ADD CONSTRAINT pk_tokens_atualizacao PRIMARY KEY (id);


--
-- Name: tb_usuarios pk_usuarios; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_usuarios
    ADD CONSTRAINT pk_usuarios PRIMARY KEY (id);


--
-- Name: tb_passos_teste uq_passos_teste_ordem; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_passos_teste
    ADD CONSTRAINT uq_passos_teste_ordem UNIQUE (plano_teste_id, numero_passo);


--
-- Name: tb_perfis uq_perfis_nome; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_perfis
    ADD CONSTRAINT uq_perfis_nome UNIQUE (nome);


--
-- Name: tb_tokens_atualizacao uq_tokens_atualizacao_hash; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_tokens_atualizacao
    ADD CONSTRAINT uq_tokens_atualizacao_hash UNIQUE (hash_token);


--
-- Name: tb_usuarios uq_usuarios_email; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_usuarios
    ADD CONSTRAINT uq_usuarios_email UNIQUE (email);


--
-- Name: idx_avaliacoes_dod_avaliador_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_avaliacoes_dod_avaliador_id ON public.tb_avaliacoes_dod USING btree (avaliado_por_usuario_id);


--
-- Name: idx_avaliacoes_dod_execucao_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_avaliacoes_dod_execucao_id ON public.tb_avaliacoes_dod USING btree (execucao_teste_id);


--
-- Name: idx_commits_git_hash; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_commits_git_hash ON public.tb_commits_git USING btree (hash_commit);


--
-- Name: idx_commits_git_repositorio_data; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_commits_git_repositorio_data ON public.tb_commits_git USING btree (repositorio_id, data_commit DESC);


--
-- Name: idx_execucoes_teste_commit_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_execucoes_teste_commit_id ON public.tb_execucoes_teste USING btree (commit_git_id);


--
-- Name: idx_execucoes_teste_dashboard; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_execucoes_teste_dashboard ON public.tb_execucoes_teste USING btree (iniciado_em DESC, status_execucao, status_dod);


--
-- Name: idx_execucoes_teste_plano_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_execucoes_teste_plano_id ON public.tb_execucoes_teste USING btree (plano_teste_id);


--
-- Name: idx_logs_auditoria_criado_em; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_logs_auditoria_criado_em ON public.tb_logs_auditoria USING btree (criado_em DESC);


--
-- Name: idx_logs_auditoria_detalhes_gin; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_logs_auditoria_detalhes_gin ON public.tb_logs_auditoria USING gin (dados_detalhes_json jsonb_path_ops) WHERE (dados_detalhes_json IS NOT NULL);


--
-- Name: idx_logs_auditoria_usuario_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_logs_auditoria_usuario_id ON public.tb_logs_auditoria USING btree (usuario_id, criado_em DESC) WHERE (usuario_id IS NOT NULL);


--
-- Name: idx_logs_auto_cura_fila_pendente; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_logs_auto_cura_fila_pendente ON public.tb_logs_auto_cura USING btree (criado_em DESC) WHERE (status_homologacao = 'PENDENTE_REVISAO'::public.tp_status_homologacao_cura);


--
-- Name: idx_logs_auto_cura_passo_exec_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_logs_auto_cura_passo_exec_id ON public.tb_logs_auto_cura USING btree (passo_execucao_id);


--
-- Name: idx_logs_auto_cura_revisor_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_logs_auto_cura_revisor_id ON public.tb_logs_auto_cura USING btree (revisado_por_usuario_id);


--
-- Name: idx_mapeamentos_dep_plano_teste_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_mapeamentos_dep_plano_teste_id ON public.tb_mapeamentos_dependencia USING btree (plano_teste_id);


--
-- Name: idx_mapeamentos_dep_projeto_camada; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_mapeamentos_dep_projeto_camada ON public.tb_mapeamentos_dependencia USING btree (projeto_id, tipo_camada);


--
-- Name: idx_midias_execucao_teste_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_midias_execucao_teste_id ON public.tb_midias_execucao USING btree (execucao_teste_id);


--
-- Name: idx_midias_pendentes_expurgo; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_midias_pendentes_expurgo ON public.tb_midias_execucao USING btree (expira_em) WHERE (esta_expurgado = false);


--
-- Name: idx_passos_execucao_passo_teste_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_passos_execucao_passo_teste_id ON public.tb_passos_execucao USING btree (passo_teste_id);


--
-- Name: idx_passos_execucao_sync_rca; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_passos_execucao_sync_rca ON public.tb_passos_execucao USING btree (execucao_teste_id, timestamp_relativo_ms) INCLUDE (numero_passo, status_passo, duracao_ms);


--
-- Name: idx_planos_teste_projeto_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_planos_teste_projeto_id ON public.tb_planos_teste USING btree (projeto_id);


--
-- Name: idx_projetos_usuarios_usuario_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_projetos_usuarios_usuario_id ON public.tb_projetos_usuarios USING btree (usuario_id);


--
-- Name: idx_repositorios_git_projeto_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_repositorios_git_projeto_id ON public.tb_repositorios_git USING btree (projeto_id);


--
-- Name: idx_tokens_atualizacao_usuario_ativos; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_tokens_atualizacao_usuario_ativos ON public.tb_tokens_atualizacao USING btree (usuario_id, expira_em) WHERE (esta_revogado = false);


--
-- Name: idx_usuarios_perfil_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX idx_usuarios_perfil_id ON public.tb_usuarios USING btree (perfil_id);


--
-- Name: tb_avaliacoes_dod trg_homologar_dod_qa; Type: TRIGGER; Schema: public; Owner: -
--

CREATE TRIGGER trg_homologar_dod_qa BEFORE INSERT ON public.tb_avaliacoes_dod FOR EACH ROW EXECUTE FUNCTION public.fn_homologar_dod_qa();


--
-- Name: tb_passos_execucao trg_sincronizar_metricas_execucao; Type: TRIGGER; Schema: public; Owner: -
--

CREATE TRIGGER trg_sincronizar_metricas_execucao AFTER INSERT OR UPDATE OF status_passo ON public.tb_passos_execucao FOR EACH ROW EXECUTE FUNCTION public.fn_sincronizar_metricas_execucao();


--
-- Name: tb_avaliacoes_dod fk_avaliacoes_dod_avaliador; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_avaliacoes_dod
    ADD CONSTRAINT fk_avaliacoes_dod_avaliador FOREIGN KEY (avaliado_por_usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE RESTRICT;


--
-- Name: tb_avaliacoes_dod fk_avaliacoes_dod_execucao; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_avaliacoes_dod
    ADD CONSTRAINT fk_avaliacoes_dod_execucao FOREIGN KEY (execucao_teste_id) REFERENCES public.tb_execucoes_teste(id) ON DELETE CASCADE;


--
-- Name: tb_commits_git fk_commits_git_repositorio; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_commits_git
    ADD CONSTRAINT fk_commits_git_repositorio FOREIGN KEY (repositorio_id) REFERENCES public.tb_repositorios_git(id) ON DELETE CASCADE;


--
-- Name: tb_execucoes_teste fk_execucoes_teste_commit; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_execucoes_teste
    ADD CONSTRAINT fk_execucoes_teste_commit FOREIGN KEY (commit_git_id) REFERENCES public.tb_commits_git(id) ON DELETE SET NULL;


--
-- Name: tb_execucoes_teste fk_execucoes_teste_plano; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_execucoes_teste
    ADD CONSTRAINT fk_execucoes_teste_plano FOREIGN KEY (plano_teste_id) REFERENCES public.tb_planos_teste(id) ON DELETE SET NULL;


--
-- Name: tb_logs_auditoria fk_logs_auditoria_usuario; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_logs_auditoria
    ADD CONSTRAINT fk_logs_auditoria_usuario FOREIGN KEY (usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE SET NULL;


--
-- Name: tb_logs_auto_cura fk_logs_auto_cura_passo_exec; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_logs_auto_cura
    ADD CONSTRAINT fk_logs_auto_cura_passo_exec FOREIGN KEY (passo_execucao_id) REFERENCES public.tb_passos_execucao(id) ON DELETE CASCADE;


--
-- Name: tb_logs_auto_cura fk_logs_auto_cura_revisor; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_logs_auto_cura
    ADD CONSTRAINT fk_logs_auto_cura_revisor FOREIGN KEY (revisado_por_usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE SET NULL;


--
-- Name: tb_mapeamentos_dependencia fk_mapeamentos_dep_plano_teste; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_mapeamentos_dependencia
    ADD CONSTRAINT fk_mapeamentos_dep_plano_teste FOREIGN KEY (plano_teste_id) REFERENCES public.tb_planos_teste(id) ON DELETE CASCADE;


--
-- Name: tb_mapeamentos_dependencia fk_mapeamentos_dep_projeto; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_mapeamentos_dependencia
    ADD CONSTRAINT fk_mapeamentos_dep_projeto FOREIGN KEY (projeto_id) REFERENCES public.tb_projetos(id) ON DELETE CASCADE;


--
-- Name: tb_midias_execucao fk_midias_execucao_teste; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_midias_execucao
    ADD CONSTRAINT fk_midias_execucao_teste FOREIGN KEY (execucao_teste_id) REFERENCES public.tb_execucoes_teste(id) ON DELETE CASCADE;


--
-- Name: tb_passos_execucao fk_passos_execucao_execucao; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_passos_execucao
    ADD CONSTRAINT fk_passos_execucao_execucao FOREIGN KEY (execucao_teste_id) REFERENCES public.tb_execucoes_teste(id) ON DELETE CASCADE;


--
-- Name: tb_passos_execucao fk_passos_execucao_passo; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_passos_execucao
    ADD CONSTRAINT fk_passos_execucao_passo FOREIGN KEY (passo_teste_id) REFERENCES public.tb_passos_teste(id) ON DELETE SET NULL;


--
-- Name: tb_passos_teste fk_passos_teste_plano; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_passos_teste
    ADD CONSTRAINT fk_passos_teste_plano FOREIGN KEY (plano_teste_id) REFERENCES public.tb_planos_teste(id) ON DELETE CASCADE;


--
-- Name: tb_planos_teste fk_planos_teste_projeto; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_planos_teste
    ADD CONSTRAINT fk_planos_teste_projeto FOREIGN KEY (projeto_id) REFERENCES public.tb_projetos(id) ON DELETE CASCADE;


--
-- Name: tb_projetos_usuarios fk_projetos_usuarios_projeto; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_projetos_usuarios
    ADD CONSTRAINT fk_projetos_usuarios_projeto FOREIGN KEY (projeto_id) REFERENCES public.tb_projetos(id) ON DELETE CASCADE;


--
-- Name: tb_projetos_usuarios fk_projetos_usuarios_usuario; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_projetos_usuarios
    ADD CONSTRAINT fk_projetos_usuarios_usuario FOREIGN KEY (usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE CASCADE;


--
-- Name: tb_repositorios_git fk_repositorios_git_projeto; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_repositorios_git
    ADD CONSTRAINT fk_repositorios_git_projeto FOREIGN KEY (projeto_id) REFERENCES public.tb_projetos(id) ON DELETE CASCADE;


--
-- Name: tb_tokens_atualizacao fk_tokens_atualizacao_usuario; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_tokens_atualizacao
    ADD CONSTRAINT fk_tokens_atualizacao_usuario FOREIGN KEY (usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE CASCADE;


--
-- Name: tb_usuarios fk_usuarios_perfil; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.tb_usuarios
    ADD CONSTRAINT fk_usuarios_perfil FOREIGN KEY (perfil_id) REFERENCES public.tb_perfis(id) ON DELETE RESTRICT;


--
-- PostgreSQL database dump complete
--



-- =====================================================
-- DADOS REAIS COMPLETOS DO BANCO QA_ANALITYCS
-- =====================================================

-- 1. Perfis de Acesso
INSERT INTO public.tb_perfis (id, nome, descricao) OVERRIDING SYSTEM VALUE VALUES
(1, 'DEV', 'Desenvolvedor: submissão de diffs, disparos manuais e visualização de RCA'),
(2, 'QA', 'Analista de Qualidade: governança de suítes, DoD e homologação de Self-Healing'),
(3, 'ADMIN', 'Administrador: controle de usuários, repositórios e infraestrutura')
ON CONFLICT (id) DO UPDATE 
SET nome = EXCLUDED.nome, descricao = EXCLUDED.descricao;

SELECT setval('public.tb_perfis_id_seq', (SELECT COALESCE(MAX(id), 1) FROM public.tb_perfis));

-- 2. Usuários
INSERT INTO public.tb_usuarios (id, nome, email, hash_senha, esta_ativo, perfil_id, criado_em) VALUES
('a8f5d4e2-a902-4300-b026-3a3ef707f82b', 'Luis', 'luis@email.com', convert_to('$2a$11$DIV0qDGQDGR4vRp3tByGd.zH5sWitX71wfT4WoGd4Chaj3Bp/p.u6', 'UTF8'), true, 3, '2026-11-06 12:31:52.351653+00'),
('2e7b1e4c-36a1-43dc-9e68-30860fb1b1f8', 'Carlos Henrique', 'carlos.henrique@email.com', convert_to('$2a$11$arvGSkW5KoQuwsvl7Ont6OGV279MGT72pp3V8irQAC/WSthSOmKm2', 'UTF8'), true, 1, '2026-11-06 12:51:09.600143+00'),
('9b841b46-8815-4170-bdb1-7131a93109f2', 'Guliguli', 'gu@email.com', convert_to('$2a$11$INQigLX2kwebrCDNBt.3OexFRDr7vWrLhsuACyy8I59IlnoqzT/ji', 'UTF8'), true, 3, '2026-11-09 13:37:44.996756+00'),
('d6e0e834-af7d-4812-8e45-e64efec084ce', 'João Silva', 'joao.silva@email.com', convert_to('$2a$11$8xsVmt0B1gnQzQWE8RUFtOFtmhC.1iYdnXlHG257lnnMNRKDxTN.O', 'UTF8'), true, 3, '2026-11-09 13:40:58.570296+00')
ON CONFLICT (id) DO UPDATE
SET nome = EXCLUDED.nome, email = EXCLUDED.email, hash_senha = EXCLUDED.hash_senha, esta_ativo = EXCLUDED.esta_ativo, perfil_id = EXCLUDED.perfil_id;

-- 3. Projetos
INSERT INTO public.tb_projetos (id, criado_em, nome, url_alvo, url_swagger) OVERRIDING SYSTEM VALUE VALUES
(1, '2026-11-05 13:23:51.208152+00', 'Demoblaze QA', 'https://www.demoblaze.com', 'https://www.demoblaze.com'),
(2, '2026-11-09 13:43:45.358147+00', 'Projeto Teste', 'https://exemplo.com', 'https://exemplo.com/swagger'),
(3, '2026-11-09 13:44:34.582324+00', 'Sistema de Gestão', 'https://gestao.exemplo.com', 'https://gestao.exemplo.com/swagger')
ON CONFLICT (id) DO UPDATE 
SET nome = EXCLUDED.nome, url_alvo = EXCLUDED.url_alvo, url_swagger = EXCLUDED.url_swagger;

SELECT setval('public.tb_projetos_id_seq', (SELECT COALESCE(MAX(id), 1) FROM public.tb_projetos));

-- 4. Vínculo N:N (Projetos <-> Usuários)
INSERT INTO public.tb_projetos_usuarios (projeto_id, usuario_id, atribuido_em) VALUES
(2, 'a8f5d4e2-a902-4300-b026-3a3ef707f82b', '2026-11-09 13:43:45.431003+00'),
(3, 'a8f5d4e2-a902-4300-b026-3a3ef707f82b', '2026-11-09 13:44:34.611393+00')
ON CONFLICT (projeto_id, usuario_id) DO NOTHING;

-- 5. Planos de Teste
INSERT INTO public.tb_planos_teste (id, criado_em, projeto_id, titulo, url_alvo, modelo_ia_utilizado, prompt_origem) OVERRIDING SYSTEM VALUE VALUES
(1, '2026-11-11 13:22:28.441085+00', 2, 'Plano Base E-commerce QA', 'https://www.demoblaze.com', 'gemini-3.5-flash-lite', 'Validar fluxo principal de navegação e catálogo no ambiente de testes.')
ON CONFLICT (id) DO UPDATE 
SET titulo = EXCLUDED.titulo, url_alvo = EXCLUDED.url_alvo, modelo_ia_utilizado = EXCLUDED.modelo_ia_utilizado, prompt_origem = EXCLUDED.prompt_origem;

SELECT setval('public.tb_planos_teste_id_seq', (SELECT COALESCE(MAX(id), 1) FROM public.tb_planos_teste));

ALTER TABLE public.tb_usuarios
    ADD COLUMN IF NOT EXISTS foto_caminho text NULL;

	ALTER TABLE public.tb_usuarios
    ADD COLUMN IF NOT EXISTS assinatura_padrao text NULL;