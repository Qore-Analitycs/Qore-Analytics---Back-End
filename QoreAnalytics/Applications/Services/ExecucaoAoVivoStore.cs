using System.Collections.Concurrent;
using QoreAnalytics.DTOs.PlaywrightDto;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Armazena o estado em tempo real das execuções Playwright MCP para acompanhamento ao vivo via polling.
    /// </summary>
    public class ExecucaoAoVivoStore
    {
        private readonly ConcurrentDictionary<int, RelatorioExecucaoMcpDto> _execucoes = new();
        private readonly ConcurrentDictionary<int, object> _locks = new();
        private int _sequenciaId;

        public ExecucaoAoVivoStore(IWebHostEnvironment env)
        {
            var pastaEvidencias = Path.Combine(env.ContentRootPath, "wwwroot", "evidencias");
            var maiorExistente = 0;

            if (Directory.Exists(pastaEvidencias))
            {
                foreach (var dir in Directory.GetDirectories(pastaEvidencias))
                {
                    if (int.TryParse(Path.GetFileName(dir), out var id) && id > maiorExistente)
                    {
                        maiorExistente = id;
                    }
                }
            }

            _sequenciaId = maiorExistente;
        }

        public int ProximoId()
        {
            return Interlocked.Increment(ref _sequenciaId);
        }

        public int ReservarId(int solicitado)
        {
            if (solicitado <= 0)
            {
                return ProximoId();
            }

            int atual;
            do
            {
                atual = Volatile.Read(ref _sequenciaId);
                if (solicitado <= atual) break;
            }
            while (Interlocked.CompareExchange(ref _sequenciaId, solicitado, atual) != atual);

            return solicitado;
        }

        public void Registrar(RelatorioExecucaoMcpDto relatorio)
        {
            _locks.GetOrAdd(relatorio.ExecucaoId, _ => new object());
            _execucoes[relatorio.ExecucaoId] = relatorio;
        }

        public void Atualizar(int execucaoId, Action<RelatorioExecucaoMcpDto> acao)
        {
            if (!_execucoes.TryGetValue(execucaoId, out var relatorio)) return;

            var gate = _locks.GetOrAdd(execucaoId, _ => new object());
            lock (gate)
            {
                acao(relatorio);
            }
        }

        public void AdicionarLog(int execucaoId, string mensagem)
        {
            Atualizar(execucaoId, r => r.Logs.Add($"[{DateTime.Now:HH:mm:ss}] {mensagem}"));
        }

        public RelatorioExecucaoMcpDto? ObterSnapshot(int execucaoId)
        {
            if (!_execucoes.TryGetValue(execucaoId, out var relatorio)) return null;

            var gate = _locks.GetOrAdd(execucaoId, _ => new object());
            lock (gate)
            {
                return Clonar(relatorio);
            }
        }

        public List<RelatorioExecucaoMcpDto> ListarSnapshots()
        {
            return _execucoes.Keys
                .Select(ObterSnapshot)
                .Where(r => r != null)
                .Cast<RelatorioExecucaoMcpDto>()
                .OrderByDescending(r => r.IniciadoEm)
                .ToList();
        }

        private static RelatorioExecucaoMcpDto Clonar(RelatorioExecucaoMcpDto r)
        {
            return new RelatorioExecucaoMcpDto
            {
                ExecucaoId = r.ExecucaoId,
                PlanoTesteId = r.PlanoTesteId,
                ProjetoId = r.ProjetoId,
                ProjetoNome = r.ProjetoNome,
                Titulo = r.Titulo,
                UrlAlvo = r.UrlAlvo,
                StatusGeral = r.StatusGeral,
                StatusDod = r.StatusDod,
                CriteriosMinimosAtingidos = r.CriteriosMinimosAtingidos,
                ConformidadePercentual = r.ConformidadePercentual,
                FocoTeste = r.FocoTeste,
                Impacto = r.Impacto,
                ArquivosAlterados = r.ArquivosAlterados.ToList(),
                PreCondicoes = r.PreCondicoes.ToList(),
                CriteriosMinimosAceitacao = r.CriteriosMinimosAceitacao.ToList(),
                MatrizRastreabilidade = r.MatrizRastreabilidade.ToList(),
                CommitInfo = r.CommitInfo == null ? null : new DTOs.PlanosTesteDto.GerarPlanoTesteDto.GitHubCommitInfoDto
                {
                    UrlRepositorio = r.CommitInfo.UrlRepositorio,
                    HashCommit = r.CommitInfo.HashCommit,
                    NomeBranch = r.CommitInfo.NomeBranch,
                    NomeAutor = r.CommitInfo.NomeAutor,
                    Mensagem = r.CommitInfo.Mensagem
                },
                IniciadoEm = r.IniciadoEm,
                FinalizadoEm = r.FinalizadoEm,
                DuracaoTotalMs = r.DuracaoTotalMs,
                TotalPassos = r.TotalPassos,
                PassosAprovados = r.PassosAprovados,
                PassosFalhos = r.PassosFalhos,
                PassosCriterioMinimoTotal = r.PassosCriterioMinimoTotal,
                PassosCriterioMinimoAprovados = r.PassosCriterioMinimoAprovados,
                VideoUrl = r.VideoUrl,
                LiveUrl = r.LiveUrl,
                ResumoExecucao = r.ResumoExecucao,
                CriadoPor = r.CriadoPor == null ? null : new AutorExecucaoDto
                {
                    Id = r.CriadoPor.Id,
                    Nome = r.CriadoPor.Nome,
                    Email = r.CriadoPor.Email,
                    Cargo = r.CriadoPor.Cargo,
                    EmpresaId = r.CriadoPor.EmpresaId,
                    Empresa = r.CriadoPor.Empresa
                },
                ExecutadoPor = r.ExecutadoPor == null ? null : new AutorExecucaoDto
                {
                    Id = r.ExecutadoPor.Id,
                    Nome = r.ExecutadoPor.Nome,
                    Email = r.ExecutadoPor.Email,
                    Cargo = r.ExecutadoPor.Cargo,
                    EmpresaId = r.ExecutadoPor.EmpresaId,
                    Empresa = r.ExecutadoPor.Empresa
                },
                AssignedDevs = r.AssignedDevs.Select(d => new DevAtribuidoDto
                {
                    Id = d.Id,
                    Nome = d.Nome,
                    Email = d.Email,
                    Cargo = d.Cargo
                }).ToList(),
                AvaliacaoDod = r.AvaliacaoDod == null ? null : new AvaliacaoDodDto
                {
                    Id = r.AvaliacaoDod.Id,
                    Decisao = r.AvaliacaoDod.Decisao,
                    JustificativaTecnica = r.AvaliacaoDod.JustificativaTecnica,
                    HashAssinatura = r.AvaliacaoDod.HashAssinatura,
                    AssinaturaBase64 = r.AvaliacaoDod.AssinaturaBase64,
                    TermoAceito = r.AvaliacaoDod.TermoAceito,
                    AssinadoEm = r.AvaliacaoDod.AssinadoEm,
                    AssinadoEmFormatado = r.AvaliacaoDod.AssinadoEmFormatado,
                    AvaliadoPor = r.AvaliacaoDod.AvaliadoPor == null ? null : new AutorExecucaoDto
                    {
                        Id = r.AvaliacaoDod.AvaliadoPor.Id,
                        Nome = r.AvaliacaoDod.AvaliadoPor.Nome,
                        Email = r.AvaliacaoDod.AvaliadoPor.Email,
                        Cargo = r.AvaliacaoDod.AvaliadoPor.Cargo,
                        EmpresaId = r.AvaliacaoDod.AvaliadoPor.EmpresaId,
                        Empresa = r.AvaliacaoDod.AvaliadoPor.Empresa
                    }
                },
                Logs = r.Logs.ToList(),
                Passos = r.Passos.Select(p => new ResultadoPassoMcpDto
                {
                    Id = p.Id,
                    Codigo = p.Codigo,
                    Titulo = p.Titulo,
                    Tipo = p.Tipo,
                    Acao = p.Acao,
                    Alvo = p.Alvo,
                    DadosTeste = p.DadosTeste,
                    Descricao = p.Descricao,
                    ResultadoEsperado = p.ResultadoEsperado,
                    CriterioMinimo = p.CriterioMinimo,
                    Status = p.Status,
                    DuracaoMs = p.DuracaoMs,
                    TimestampRelativoMs = p.TimestampRelativoMs,
                    Diagnostico = p.Diagnostico,
                    Erro = p.Erro,
                    ScreenshotAntesUrl = p.ScreenshotAntesUrl,
                    ScreenshotDepoisUrl = p.ScreenshotDepoisUrl,
                    Acoes = p.Acoes.Select(a => new RegistroAcaoMcpDto
                    {
                        Iteracao = a.Iteracao,
                        Acao = a.Acao,
                        Target = a.Target,
                        Valor = a.Valor,
                        Motivo = a.Motivo,
                        Sucesso = a.Sucesso,
                        Erro = a.Erro
                    }).ToList()
                }).ToList()
            };
        }
    }
}
