using QoreAnalytics.Applications.Conversoes;
using QoreAnalytics.DTOs.PassosTesteDto;
using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Regras de negócio e orquestração CRUD para os passos de um plano de teste.
    /// </summary>
    public class PassosTesteService : IGeradorPlanoTeste
    {
        private static readonly Regex RegexUrlNoTexto = new(
            @"https?://[^\s""'<>]+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly IPassosTesteRepository _passosTesteRepository;
        private readonly GeminiClientService _geminiClient;
        private readonly IGitHubDiffPort? _gitHubDiff;
        private readonly IRepositorioRepository? _repositorioRepository;
        private readonly IProjetoRepository? _projetoRepository;
        private readonly IAppCacheService? _cache;
        private readonly ISegurancaSiteService? _segurancaSite;

        public PassosTesteService(
            IPassosTesteRepository passosTesteRepository,
            GeminiClientService geminiClient,
            IGitHubDiffPort? gitHubDiff = null,
            IRepositorioRepository? repositorioRepository = null,
            IProjetoRepository? projetoRepository = null,
            IAppCacheService? cache = null,
            ISegurancaSiteService? segurancaSite = null)
        {
            _passosTesteRepository = passosTesteRepository;
            _geminiClient = geminiClient;
            _gitHubDiff = gitHubDiff;
            _repositorioRepository = repositorioRepository;
            _projetoRepository = projetoRepository;
            _cache = cache;
            _segurancaSite = segurancaSite;
        }

        public List<LerPassosTesteDto> Listar()
        {
            if (_cache == null)
            {
                return CarregarTodosPassos();
            }

            return _cache.GetOrCreate(CacheNamespaces.Planos, "passos-all", CarregarTodosPassos);
        }

        public List<LerPassosTesteDto> ListarPorPlanoId(int planoTesteId)
        {
            if (planoTesteId <= 0)
            {
                throw new DomainException("Informe um ID de plano de teste válido.");
            }

            if (_cache == null)
            {
                return CarregarPassosPorPlano(planoTesteId);
            }

            return _cache.GetOrCreate(
                CacheNamespaces.Planos,
                CacheKeyBuilder.Build("passos-plano", planoTesteId),
                () => CarregarPassosPorPlano(planoTesteId));
        }

        public LerPassosTesteDto ObterPorId(int id)
        {
            if (_cache == null)
            {
                return CarregarPassoPorId(id);
            }

            return _cache.GetOrCreate(
                CacheNamespaces.Planos,
                CacheKeyBuilder.Build("passo-id", id),
                () => CarregarPassoPorId(id));
        }

        private List<LerPassosTesteDto> CarregarTodosPassos()
        {
            List<TbPassosTeste> passos = _passosTesteRepository.Listar();
            return passos.Select(PassosTesteParaDTO.ConverterParaDto).ToList();
        }

        private List<LerPassosTesteDto> CarregarPassosPorPlano(int planoTesteId)
        {
            if (_passosTesteRepository.ObterPlanoPorId(planoTesteId) == null)
            {
                throw new KeyNotFoundException($"Plano de teste com ID {planoTesteId} não foi encontrado.");
            }

            List<TbPassosTeste> passos = _passosTesteRepository.ListarPorPlanoId(planoTesteId);
            return passos.Select(PassosTesteParaDTO.ConverterParaDto).ToList();
        }

        private LerPassosTesteDto CarregarPassoPorId(int id)
        {
            TbPassosTeste? passo = _passosTesteRepository.ObterPorId(id);
            if (passo == null)
            {
                throw new KeyNotFoundException($"Passo de teste com ID {id} não foi encontrado.");
            }

            return PassosTesteParaDTO.ConverterParaDto(passo);
        }

        public LerPassosTesteDto Adicionar(CriarPassosTesteDto dto)
        {
            ValidarDadosPasso(
                dto.PlanoTesteId,
                dto.NumeroPasso,
                dto.TipoTeste,
                dto.TituloPasso,
                dto.AcaoExecucao,
                idPassoAtual: null);

            TbPassosTeste novoPasso = new TbPassosTeste
            {
                PlanoTesteId = dto.PlanoTesteId,
                NumeroPasso = dto.NumeroPasso,
                TipoTeste = dto.TipoTeste,
                TituloPasso = dto.TituloPasso.Trim(),
                AcaoExecucao = dto.AcaoExecucao.Trim(),
                ResultadoEsperado = NormalizarOpcional(dto.ResultadoEsperado),
                EhCriterioCriticoDod = dto.EhCriterioCriticoDod,
                EhSeletorEstrito = dto.EhSeletorEstrito,
                CodigoIdentificador = NormalizarOpcional(dto.CodigoIdentificador)
            };

            _passosTesteRepository.Adicionar(novoPasso);
            InvalidarCachePlanos();
            return PassosTesteParaDTO.ConverterParaDto(novoPasso);
        }

        public LerPassosTesteDto Atualizar(int id, AtualizarPassosTesteDto dto)
        {
            TbPassosTeste? passoBanco = _passosTesteRepository.ObterPorId(id);
            if (passoBanco == null)
            {
                throw new KeyNotFoundException($"Passo de teste com ID {id} não foi encontrado.");
            }

            ValidarDadosPasso(
                dto.PlanoTesteId,
                dto.NumeroPasso,
                dto.TipoTeste,
                dto.TituloPasso,
                dto.AcaoExecucao,
                idPassoAtual: id);

            passoBanco.PlanoTesteId = dto.PlanoTesteId;
            passoBanco.NumeroPasso = dto.NumeroPasso;
            passoBanco.TipoTeste = dto.TipoTeste;
            passoBanco.TituloPasso = dto.TituloPasso.Trim();
            passoBanco.AcaoExecucao = dto.AcaoExecucao.Trim();
            passoBanco.ResultadoEsperado = NormalizarOpcional(dto.ResultadoEsperado);
            passoBanco.EhCriterioCriticoDod = dto.EhCriterioCriticoDod;
            passoBanco.EhSeletorEstrito = dto.EhSeletorEstrito;
            passoBanco.CodigoIdentificador = NormalizarOpcional(dto.CodigoIdentificador);

            _passosTesteRepository.Atualizar(passoBanco);
            InvalidarCachePlanos();
            return PassosTesteParaDTO.ConverterParaDto(passoBanco);
        }

        public void Remover(int id)
        {
            TbPassosTeste? passoBanco = _passosTesteRepository.ObterPorId(id);
            if (passoBanco == null)
            {
                throw new KeyNotFoundException($"Passo de teste com ID {id} não foi encontrado.");
            }

            _passosTesteRepository.Remover(passoBanco);
            InvalidarCachePlanos();
        }

        private void InvalidarCachePlanos() =>
            _cache?.InvalidateNamespace(CacheNamespaces.Planos, CacheNamespaces.Dashboard);

        private void ValidarDadosPasso(
            int planoTesteId,
            short numeroPasso,
            TpTipoTeste tipoTeste,
            string tituloPasso,
            string acaoExecucao,
            int? idPassoAtual)
        {
            if (planoTesteId <= 0)
            {
                throw new DomainException("É obrigatório vincular o passo de teste a um plano de teste válido.");
            }

            if (_passosTesteRepository.ObterPlanoPorId(planoTesteId) == null)
            {
                throw new KeyNotFoundException($"Plano de teste com ID {planoTesteId} não foi encontrado.");
            }

            if (numeroPasso <= 0)
            {
                throw new DomainException("O número do passo deve ser maior que zero.");
            }

            if (_passosTesteRepository.NumeroPassoExiste(planoTesteId, numeroPasso, idPassoAtual))
            {
                throw new DomainException($"Já existe um passo com o número {numeroPasso} cadastrado neste plano de teste.");
            }

            if (!Enum.IsDefined(typeof(TpTipoTeste), tipoTeste))
            {
                throw new DomainException("O tipo de teste informado é inválido.");
            }

            if (string.IsNullOrWhiteSpace(tituloPasso))
            {
                throw new DomainException("O título do passo é obrigatório.");
            }

            if (string.IsNullOrWhiteSpace(acaoExecucao))
            {
                throw new DomainException("A ação de execução do passo é obrigatória.");
            }
        }

        private static string? NormalizarOpcional(string? valor)
        {
            return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
        }

        private const string prePrompt = "Você é um Arquiteto de QA (ISTQB, ISO/IEC/IEEE 29119). Transforme o objetivo do usuário (e eventual diff de Pull Request/Commit) em um roteiro estruturado de casos de teste E2E executáveis por um agente Playwright em navegador real (navegar, clicar, preencher, selecionar, upload, verificar).\r\n\r\nRegras:\r\n- SEGURANÇA OBRIGATÓRIA: se o site alvo ou o pedido envolver site malicioso (phishing, malware, golpe), conteúdo sensível impróprio ou conteúdo pornográfico (+18/adulto/NSFW), NÃO gere roteiro de teste e responda exclusivamente com {\"siteIndevido\":true,\"categoriaRisco\":\"PORNOGRAFICO|CONTEUDO_SENSIVEL|MALICIOSO\",\"motivoBloqueio\":\"motivo objetivo em português\",\"passos\":[]}.\r\n- Cada passo é um caso de teste atômico com id sequencial (1, 2, 3...).\r\n- Preencha os campos de governança da suíte: focoTeste (ex.: \"Caminho Feliz, Validação Negativa e Borda\"), impacto (\"Alto\"|\"Médio\"|\"Baixo\"), arquivosAlterados (lista de arquivos impactados), preCondicoes (lista de 2 a 5 pré-condições gerais para execução) e criteriosMinimosAceitacao (lista de 2 a 5 critérios de aceite DoD da suíte).\r\n- Cobertura obrigatória de QA: englobe casos de teste dos tipos Funcional (Caminho Feliz), Regressão, Negativo e Borda, aplicando as técnicas de Partição de Equivalência, Análise de Valor Limite, Transição de Estado e Teste Baseado em Risco (cobrindo Funcional, Regra de Negócio e Segurança). Marque como \"criterioMinimo\": true os casos de prioridade Crítica ou Alta essenciais para o DoD.\r\n- Fidelidade estrita ao pedido do usuário: NÃO invente fluxos não solicitados quando o usuário deu passos explícitos, e PRESERVE TODA condição (\"se...\", \"caso...\", \"apenas se...\", \"somente quando...\"), quantidade ou filtro tanto em \"descricao\" quanto em \"resultadoEsperado\" (ex.: se o pedido diz \"clicar no 4º item se for iPhone ou notebook\", o resultadoEsperado deve exigir explicitamente que o 4º item seja iPhone/notebook antes do clique e falhar caso seja outro produto).\r\n- Se o usuário pedir várias tentativas (ex.: \"2 e-mails aleatórios\"), crie um passo por tentativa.\r\n- Teste negativo e de borda: a rejeição/bloqueio ou mensagem de validação é o resultado esperado (se o sistema bloquear a entrada inválida, o teste passou).\r\n- Se o usuário pedir uma quantidade de passos, obedeça exatamente. Sem limite artificial.\r\n- Valores permitidos para acao: navegar|clicar|preencher|selecionar|upload|verificar.\r\n- Quando houver campo ou botão de upload de imagem/capa/foto/anexo, inclua passo com acao=\"upload\" (o Quantum enviará automaticamente sua imagem fixa de registro).\r\n- \"alvo\" é a rota ou o seletor; \"descricao\" é a instrução completa e executável na UI; \"dadosTeste\" são os valores exatos de entrada/validação; \"resultadoEsperado\" deve ser verificável objetivamente na interface.\r\n- TODOS os campos de texto (inclusive \"dadosTeste\") devem ser strings simples, nunca objetos JSON.\r\n\r\nResponda SOMENTE com JSON neste formato:\r\n{\"siteIndevido\":false,\"categoriaRisco\":\"SEGURO\",\"motivoBloqueio\":\"\",\"titulo\":\"\",\"focoTeste\":\"Caminho Feliz e Casos de Borda\",\"impacto\":\"Médio\",\"arquivosAlterados\":[],\"preCondicoes\":[\"\"],\"criteriosMinimosAceitacao\":[\"\"],\"passos\":[{\"id\":1,\"titulo\":\"\",\"acao\":\"navegar\",\"alvo\":\"\",\"descricao\":\"\",\"dadosTeste\":\"\",\"resultadoEsperado\":\"\",\"criterioMinimo\":true}]}";

        public async Task<string> GerarRespostaAsync(string prompt)
        {
            if (_segurancaSite != null)
            {
                await _segurancaSite.ValidarSiteAntesDeAcessarAsync(null, prompt);
            }

            return await _geminiClient.GerarJsonAsync(prePrompt, prompt, temperature: 0.15);
        }

        public Task<GerarPlanoTesteDto> GerarPlanoAsync(string prompt)
        {
            return GerarRoteiroAsync(new GerarRoteiroRequest { Prompt = prompt });
        }

        public async Task<GerarPlanoTesteDto> GerarRoteiroAsync(
            GerarRoteiroRequest request,
            CancellationToken ct = default)
        {
            var (urlGit, branchGit, shaGit) = ResolverEntradaGitHub(request);
            var promptLimpo = NormalizarOpcional(request.Prompt);
            var urlAlvoLimpa = NormalizarCampoOpcional(request.UrlAlvo)
                ?? ObterUrlAlvoDoProjeto(request.ProjetoId);

            if (string.IsNullOrWhiteSpace(promptLimpo) && string.IsNullOrWhiteSpace(urlGit))
            {
                throw new DomainException(
                    "Informe o prompt do fluxo, a URL do Pull Request / Commit ou vincule um repositório Git ativo ao projeto.");
            }

            if (_segurancaSite != null)
            {
                await _segurancaSite.ValidarSiteAntesDeAcessarAsync(
                    urlAlvoLimpa ?? ExtrairUrlAlvoDoTexto(promptLimpo),
                    promptLimpo,
                    string.IsNullOrWhiteSpace(urlGit) ? null : new[] { urlGit },
                    ct);
            }

            GitHubDiffContextoDto? gitCtx = null;
            if (!string.IsNullOrWhiteSpace(urlGit) && _gitHubDiff != null)
            {
                gitCtx = await _gitHubDiff.ExtrairContextoAsync(
                    urlGit,
                    branchGit,
                    shaGit,
                    request.GithubToken,
                    ct);
            }

            var promptEnriquecido = MontarPromptComContexto(urlAlvoLimpa, promptLimpo, gitCtx);
            const int maxTentativas = 2;

            for (var tentativa = 1; tentativa <= maxTentativas; tentativa++)
            {
                var texto = await _geminiClient.GerarJsonAsync(prePrompt, promptEnriquecido, ct, temperature: 0.15);
                if (TryConverterPlano(texto, out var plano))
                {
                    var agoraUtc = DateTime.UtcNow;
                    plano.ProjetoId = request.ProjetoId is > 0 ? request.ProjetoId : null;
                    plano.Data = TimeZoneInfo
                        .ConvertTimeFromUtc(agoraUtc, ObterFusoBrasilia())
                        .ToString("dd/MM/yyyy");

                    if (!string.IsNullOrWhiteSpace(urlAlvoLimpa))
                    {
                        plano.UrlAlvo = urlAlvoLimpa;
                    }
                    EnriquecerPlanoComFallbacks(plano, gitCtx, shaGit, ObterNomeUsuarioDoProjeto(request.ProjetoId));
                    return plano;
                }
            }

            throw new DomainException("A IA retornou um formato inválido. Tente novamente.");
        }

        public static string? ExtrairUrlAlvoDoTexto(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;

            foreach (Match m in RegexUrlNoTexto.Matches(texto))
            {
                var candidato = m.Value.Trim().TrimEnd('.', ',', ';', ')', ']', '>', '"', '\'');
                if (!Uri.TryCreate(candidato, UriKind.Absolute, out var uri)) continue;
                if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) continue;

                // Ignora links de código do GitHub (mas aceita páginas hospedadas em *.github.io)
                if (uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
                    uri.Host.Equals("www.github.com", StringComparison.OrdinalIgnoreCase) ||
                    uri.Host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                return uri.ToString();
            }

            return null;
        }

        private string? ObterUrlAlvoDoProjeto(int? projetoId)
        {
            if (projetoId is not > 0 || _projetoRepository == null) return null;

            try
            {
                var projeto = _projetoRepository.ObterPorId(projetoId.Value);
                return ExtrairUrlAlvoDoTexto(projeto?.UrlAlvo);
            }
            catch
            {
                return null;
            }
        }

        private string? ObterNomeUsuarioDoProjeto(int? projetoId)
        {
            if (projetoId is not > 0 || _projetoRepository == null) return null;

            try
            {
                var projeto = _projetoRepository.ObterPorId(projetoId.Value);
                var nomeUsuario = projeto?.Usuarios.FirstOrDefault()?.Nome;
                return string.IsNullOrWhiteSpace(nomeUsuario) ? null : nomeUsuario.Trim();
            }
            catch
            {
                return null;
            }
        }

        private static TimeZoneInfo ObterFusoBrasilia()
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(
                    OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");
            }
            catch
            {
                return TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "Brasília", "Brasília");
            }
        }

        private (string? Url, string? Branch, string? CommitSha) ResolverEntradaGitHub(GerarRoteiroRequest request)
        {
            var urlPr = NormalizarCampoOpcional(request.UrlPullRequest);
            var branch = NormalizarCampoOpcional(request.Branch);
            var commitSha = NormalizarCampoOpcional(request.CommitSha);

            if (!string.IsNullOrWhiteSpace(urlPr))
            {
                return (urlPr, branch, commitSha);
            }

            if (request.ProjetoId is > 0 && _repositorioRepository != null)
            {
                try
                {
                    var urlAlvo = NormalizarCampoOpcional(request.UrlAlvo);
                    var prompt = NormalizarOpcional(request.Prompt);

                    var repo = _repositorioRepository
                        .listarRepositorios()
                        .FirstOrDefault(r => r.ProjetoId == request.ProjetoId.Value && r.EstaAtivo);

                    if (repo != null && !string.IsNullOrWhiteSpace(repo.UrlRepositorio) &&
                        (!string.IsNullOrWhiteSpace(branch) ||
                         !string.IsNullOrWhiteSpace(commitSha) ||
                         string.IsNullOrWhiteSpace(urlAlvo) ||
                         string.IsNullOrWhiteSpace(prompt)))
                    {
                        return (
                            repo.UrlRepositorio.Trim(),
                            branch ?? NormalizarOpcional(repo.BranchPadrao),
                            commitSha ?? NormalizarOpcional(repo.HashCommit));
                    }
                }
                catch
                {
                    // Ignora falha na leitura opcional de tb_repositorios_git (ex.: colunas legadas nulas)
                }
            }

            return (null, branch, commitSha);
        }

        private static string? NormalizarCampoOpcional(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor)) return null;
            var v = valor.Trim();
            return v.Equals("null", StringComparison.OrdinalIgnoreCase) ||
                   v.Equals("string", StringComparison.OrdinalIgnoreCase)
                ? null
                : v;
        }

        private static string MontarPromptComContexto(
            string? urlAlvo,
            string? prompt,
            GitHubDiffContextoDto? gitCtx)
        {
            var partes = new List<string>();

            if (!string.IsNullOrWhiteSpace(urlAlvo))
            {
                partes.Add($"URL Alvo da aplicação: {urlAlvo}");
            }

            if (!string.IsNullOrWhiteSpace(prompt))
            {
                partes.Add($"Objetivo / Regra de negócio solicitada:\n{prompt}");
            }

            if (gitCtx != null)
            {
                partes.Add($"Contexto GitHub ({gitCtx.UrlOriginal}):");
                if (gitCtx.ArquivosAlterados.Count > 0)
                {
                    partes.Add($"Arquivos alterados ({gitCtx.ArquivosAlterados.Count}): {string.Join(", ", gitCtx.ArquivosAlterados)}");
                }
                if (!string.IsNullOrWhiteSpace(gitCtx.ResumoDiff))
                {
                    partes.Add($"Diff / Alterações:\n{gitCtx.ResumoDiff}");
                }
                if (string.IsNullOrWhiteSpace(prompt))
                {
                    partes.Add("Analise o commit/PR e os arquivos alterados acima para gerar casos de teste E2E abrangentes cobrindo Funcional (Caminho Feliz), Regressão, Validação Negativa e Casos de Borda.");
                }
            }

            return string.Join("\n\n", partes);
        }

        private static void EnriquecerPlanoComFallbacks(
            GerarPlanoTesteDto plano,
            GitHubDiffContextoDto? gitCtx,
            string? shaGit = null,
            string? nomeUsuarioProjeto = null)
        {
            if (gitCtx != null)
            {
                var commitInfo = gitCtx.ParaCommitInfo();
                if (string.IsNullOrWhiteSpace(plano.Commit) && !string.IsNullOrWhiteSpace(commitInfo.HashCommit))
                {
                    plano.Commit = commitInfo.HashCommit;
                }
                if (string.IsNullOrWhiteSpace(plano.Nome) && !string.IsNullOrWhiteSpace(commitInfo.NomeAutor))
                {
                    plano.Nome = commitInfo.NomeAutor;
                }
                foreach (var arq in gitCtx.ArquivosAlterados)
                {
                    if (!plano.ArquivosAlterados.Contains(arq, StringComparer.OrdinalIgnoreCase))
                    {
                        plano.ArquivosAlterados.Add(arq);
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(plano.Commit) && !string.IsNullOrWhiteSpace(shaGit))
            {
                plano.Commit = shaGit;
            }

            if (!string.IsNullOrWhiteSpace(plano.Commit) &&
                !plano.Commit.Equals("N/A", StringComparison.OrdinalIgnoreCase) &&
                plano.Commit.Trim().Length > 7)
            {
                plano.Commit = plano.Commit.Trim()[..7];
            }
            else if (string.IsNullOrWhiteSpace(plano.Commit))
            {
                plano.Commit = "N/A";
            }

            if (string.IsNullOrWhiteSpace(plano.Nome))
            {
                plano.Nome = !string.IsNullOrWhiteSpace(nomeUsuarioProjeto)
                    ? nomeUsuarioProjeto
                    : "QA Automation";
            }

            for (var i = 0; i < plano.Passos.Count; i++)
            {
                var p = plano.Passos[i];
                var num = p.Id > 0 ? p.Id : i + 1;
                p.Id = num;
                p.Titulo = p.ObterTituloNormalizado(num);
                p.Acao = p.ObterAcaoNormalizada();
            }

            if (string.IsNullOrWhiteSpace(plano.FocoTeste))
            {
                plano.FocoTeste = "Caminho Feliz e Validação";
            }

            if (string.IsNullOrWhiteSpace(plano.Impacto))
            {
                plano.Impacto = "Médio";
            }

            if (plano.PreCondicoes.Count == 0)
            {
                plano.PreCondicoes.Add("Ambiente alvo acessível e disponível para execução E2E.");
            }

            if (plano.CriteriosMinimosAceitacao.Count == 0)
            {
                plano.CriteriosMinimosAceitacao = plano.Passos
                    .Where(p => p.CriterioMinimo && !string.IsNullOrWhiteSpace(p.ResultadoEsperado))
                    .Select(p => p.ResultadoEsperado)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(5)
                    .ToList();

                if (plano.CriteriosMinimosAceitacao.Count == 0)
                {
                    plano.CriteriosMinimosAceitacao.Add("Todos os casos marcados como critério mínimo aprovados sem erro bloqueante.");
                }
            }
        }

        private static bool TryConverterPlano(string texto, out GerarPlanoTesteDto plano)
        {
            plano = new GerarPlanoTesteDto();
            if (string.IsNullOrWhiteSpace(texto)) return false;

            try
            {
                using var doc = JsonDocument.Parse(texto, new JsonDocumentOptions
                {
                    AllowTrailingCommas = true,
                    CommentHandling = JsonCommentHandling.Skip
                });

                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Array)
                {
                    var items = root.EnumerateArray().ToList();
                    if (items.Count == 1 && items[0].ValueKind == JsonValueKind.Object &&
                        TemPropriedade(items[0], "passos"))
                    {
                        root = items[0];
                    }
                    else
                    {
                        plano.Titulo = "Plano de Teste E2E";
                        plano.Passos = LerPassosArray(root);
                        return plano.Passos.Count > 0;
                    }
                }

                if (root.ValueKind != JsonValueKind.Object) return false;

                if (LerBool(root, "siteIndevido", padrao: false))
                {
                    var cat = LerTexto(root, "categoriaRisco");
                    var motivo = LerTexto(root, "motivoBloqueio");
                    throw new SiteIndevidoException(
                        string.IsNullOrWhiteSpace(cat) ? "INDEVIDO" : cat,
                        string.IsNullOrWhiteSpace(motivo)
                            ? "Alerta de site indevido: a IA identificou conteúdo malicioso, sensível ou pornográfico e bloqueou o acesso."
                            : (motivo.StartsWith("Alerta de site indevido", StringComparison.OrdinalIgnoreCase)
                                ? motivo
                                : $"Alerta de site indevido: {motivo}"));
                }

                plano.Titulo = LerTexto(root, "titulo");
                plano.Commit = LerTexto(root, "commit");
                plano.Nome = LerTexto(root, "nome");
                plano.FocoTeste = LerTexto(root, "focoTeste");
                plano.Impacto = LerTexto(root, "impacto");
                plano.ArquivosAlterados = LerListaTexto(root, "arquivosAlterados");
                plano.PreCondicoes = LerListaTexto(root, "preCondicoes");
                plano.CriteriosMinimosAceitacao = LerListaTexto(root, "criteriosMinimosAceitacao");
                plano.UrlAlvo = LerTexto(root, "urlAlvo");
                plano.Passos = LerPassos(root);

                return plano.Passos.Count > 0 || !string.IsNullOrWhiteSpace(plano.Titulo);
            }
            catch (JsonException)
            {
                return false;
            }
        }

        private static List<PassoTesteDto> LerPassos(JsonElement root)
        {
            if (!TryGetPropertyIgnoreCase(root, "passos", out var arr) ||
                arr.ValueKind != JsonValueKind.Array)
            {
                return new List<PassoTesteDto>();
            }

            return LerPassosArray(arr);
        }

        private static List<PassoTesteDto> LerPassosArray(JsonElement arr)
        {
            var lista = new List<PassoTesteDto>();
            var indice = 1;

            foreach (var item in arr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;

                var id = LerInt(item, "id", indice);

                lista.Add(new PassoTesteDto
                {
                    Id = id > 0 ? id : indice,
                    Titulo = LerTexto(item, "titulo"),
                    Acao = LerTexto(item, "acao"),
                    Alvo = LerTexto(item, "alvo"),
                    Descricao = LerTexto(item, "descricao"),
                    DadosTeste = LerTexto(item, "dadosTeste"),
                    ResultadoEsperado = LerTexto(item, "resultadoEsperado"),
                    CriterioMinimo = LerBool(item, "criterioMinimo", padrao: true)
                });

                indice++;
            }

            return lista;
        }

        private static bool TemPropriedade(JsonElement obj, string nome) =>
            TryGetPropertyIgnoreCase(obj, nome, out _);

        private static bool TryGetPropertyIgnoreCase(JsonElement obj, string nome, out JsonElement value)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (string.Equals(prop.Name, nome, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }

            value = default;
            return false;
        }

        private static string LerTexto(JsonElement obj, string prop)
        {
            if (!TryGetPropertyIgnoreCase(obj, prop, out var el)) return string.Empty;

            return el.ValueKind switch
            {
                JsonValueKind.String => el.GetString() ?? string.Empty,
                JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
                JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => el.ToString(),
                JsonValueKind.Array => string.Join("; ", el.EnumerateArray().Select(x =>
                    x.ValueKind == JsonValueKind.String ? (x.GetString() ?? string.Empty) : x.GetRawText())),
                JsonValueKind.Object => el.GetRawText(),
                _ => string.Empty
            };
        }

        private static int LerInt(JsonElement obj, string prop, int padrao)
        {
            if (!TryGetPropertyIgnoreCase(obj, prop, out var el)) return padrao;
            if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var n)) return n;
            if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out var s)) return s;
            return padrao;
        }

        private static bool LerBool(JsonElement obj, string prop, bool padrao)
        {
            if (!TryGetPropertyIgnoreCase(obj, prop, out var el)) return padrao;
            if (el.ValueKind == JsonValueKind.True) return true;
            if (el.ValueKind == JsonValueKind.False) return false;
            if (el.ValueKind == JsonValueKind.String && bool.TryParse(el.GetString(), out var b)) return b;
            return padrao;
        }

        private static List<string> LerListaTexto(JsonElement obj, string prop)
        {
            if (!TryGetPropertyIgnoreCase(obj, prop, out var el)) return new List<string>();

            if (el.ValueKind == JsonValueKind.Array)
            {
                return el.EnumerateArray()
                    .Select(x => x.ValueKind == JsonValueKind.String ? (x.GetString() ?? string.Empty) : x.GetRawText())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .ToList();
            }

            if (el.ValueKind == JsonValueKind.String)
            {
                var s = el.GetString();
                return string.IsNullOrWhiteSpace(s) ? new List<string>() : new List<string> { s };
            }

            return new List<string>();
        }

    }
}
