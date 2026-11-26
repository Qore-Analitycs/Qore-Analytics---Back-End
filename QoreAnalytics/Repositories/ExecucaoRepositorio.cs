using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;
using QoreAnalytics.DTOs.PlaywrightDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace QoreAnalytics.Repositories
{
    /// <summary>
    /// Adapter PostgreSQL para persistência e consulta de planos gerados, execuções, mídias, autoria e pareceres DoD.
    /// </summary>
    public class ExecucaoRepositorio : IExecucaoRepositorio
    {
        private const string AcaoExecucao = "EXECUTAR_TESTE";
        private const string AcaoSalvarRoteiro = "SALVAR_ROTEIRO";
        private const string AcaoAvaliacaoDod = "AVALIAR_DOD";

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        };

        private readonly QaAnalitycsContext _context;

        public ExecucaoRepositorio(QaAnalitycsContext context)
        {
            _context = context;
        }

        public async Task<AutorExecucaoDto?> ObterAutorPorIdAsync(Guid usuarioId, CancellationToken ct = default)
        {
            var usuario = await _context.TbUsuarios
                .AsNoTracking()
                .Include(u => u.Perfil)
                .FirstOrDefaultAsync(u => u.Id == usuarioId, ct);

            return usuario == null ? null : MapearAutor(usuario);
        }

        public async Task<PlanoListAllDto> SalvarPlanoRoteiroAsync(
            SalvarRoteiroDbCommand command,
            CancellationToken ct = default)
        {
            if (command.ProjetoId <= 0)
            {
                throw new DomainException("Informe um projetoId válido para salvar o roteiro.");
            }

            var projeto = await _context.TbProjetos
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == command.ProjetoId, ct)
                ?? throw new KeyNotFoundException($"Projeto com ID {command.ProjetoId} não foi encontrado.");

            AutorExecucaoDto? autor = null;
            if (command.UsuarioId.HasValue)
            {
                autor = await ObterAutorPorIdAsync(command.UsuarioId.Value, ct)
                    ?? throw new KeyNotFoundException($"Usuário com ID {command.UsuarioId.Value} não foi encontrado.");
            }

            var tituloNormalizado = NormalizarTituloPlano(command.Titulo);
            var agora = DateTime.UtcNow;

            if (_context.Database.CurrentTransaction != null)
            {
                return await PersistirPlanoRoteiroInternoAsync(command, projeto.Nome, autor, tituloNormalizado, agora, ct);
            }

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                _context.ChangeTracker.Clear();
                await using var tx = await _context.Database.BeginTransactionAsync(ct);
                var salvo = await PersistirPlanoRoteiroInternoAsync(command, projeto.Nome, autor, tituloNormalizado, agora, ct);
                await tx.CommitAsync(ct);
                return salvo;
            });
        }

        private async Task<PlanoListAllDto> PersistirPlanoRoteiroInternoAsync(
            SalvarRoteiroDbCommand command,
            string projetoNome,
            AutorExecucaoDto? autor,
            string tituloNormalizado,
            DateTime agora,
            CancellationToken ct)
        {
            var (plano, passosBanco) = await CriarPlanoEPassosAsync(
                command.ProjetoId,
                tituloNormalizado,
                command.UrlAlvo,
                "gemini",
                command.PromptOrigem,
                command.Passos,
                agora,
                ct);

            _context.TbLogsAuditoria.Add(new TbLogsAuditorium
            {
                CriadoEm = agora,
                UsuarioId = autor?.Id,
                EnderecoIp = command.EnderecoIp,
                NomeAcao = AcaoSalvarRoteiro,
                RecursoAfetado = $"planos/{plano.Id}",
                AgenteUsuario = NormalizarOpcional(command.AgenteUsuario),
                DadosDetalhesJson = JsonSerializer.Serialize(new
                {
                    planoTesteId = plano.Id,
                    projetoId = command.ProjetoId,
                    titulo = tituloNormalizado,
                    totalPassos = passosBanco.Count,
                    cargo = autor?.Cargo ?? "ANONIMO"
                }, JsonOpts)
            });

            await _context.SaveChangesAsync(ct);

            plano.TbPassosTestes = passosBanco;
            var dto = MapearPlanoListAll(plano);
            dto.ProjetoNome = projetoNome;
            return dto;
        }

        public async Task<ExecucaoInicialCriada> CriarExecucaoInicialAsync(
            CriarExecucaoDbCommand command,
            CancellationToken ct = default)
        {
            AutorExecucaoDto? autor = null;
            if (command.UsuarioId.HasValue)
            {
                autor = await ObterAutorPorIdAsync(command.UsuarioId.Value, ct)
                    ?? throw new KeyNotFoundException($"Usuário com ID {command.UsuarioId.Value} não foi encontrado.");
            }

            string? projetoNome = null;
            if (command.ProjetoId.HasValue)
            {
                var projeto = await _context.TbProjetos
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == command.ProjetoId.Value, ct)
                    ?? throw new KeyNotFoundException($"Projeto com ID {command.ProjetoId.Value} não foi encontrado.");

                projetoNome = projeto.Nome;
            }

            var tituloNormalizado = NormalizarTituloPlano(command.Titulo);
            var agora = DateTime.UtcNow;

            if (_context.Database.CurrentTransaction != null)
            {
                return await PersistirExecucaoInicialAsync(
                    command, autor, projetoNome, tituloNormalizado, agora, ct);
            }

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                _context.ChangeTracker.Clear();
                await using var tx = await _context.Database.BeginTransactionAsync(ct);
                var criada = await PersistirExecucaoInicialAsync(
                    command, autor, projetoNome, tituloNormalizado, agora, ct);
                await tx.CommitAsync(ct);
                return criada;
            });
        }

        private async Task<ExecucaoInicialCriada> PersistirExecucaoInicialAsync(
            CriarExecucaoDbCommand command,
            AutorExecucaoDto? autor,
            string? projetoNome,
            string tituloNormalizado,
            DateTime agora,
            CancellationToken ct)
        {
            int? planoTesteId = null;
            int? projetoIdEfetivo = command.ProjetoId;
            var passoTesteIdPorNumero = new Dictionary<int, int>();

            if (command.PlanoTesteId.HasValue && command.PlanoTesteId.Value > 0)
            {
                var planoExistente = await _context.TbPlanosTestes
                    .AsNoTracking()
                    .Include(p => p.Projeto)
                    .Include(p => p.TbPassosTestes)
                    .FirstOrDefaultAsync(p => p.Id == command.PlanoTesteId.Value, ct)
                    ?? throw new KeyNotFoundException($"Plano de teste com ID {command.PlanoTesteId.Value} não foi encontrado.");

                planoTesteId = planoExistente.Id;
                projetoIdEfetivo = planoExistente.ProjetoId;
                projetoNome ??= planoExistente.Projeto?.Nome;

                foreach (var passo in planoExistente.TbPassosTestes)
                {
                    passoTesteIdPorNumero[passo.NumeroPasso] = passo.Id;
                }
            }
            else if (command.ProjetoId.HasValue)
            {
                var (plano, passosBanco) = await CriarPlanoEPassosAsync(
                    command.ProjetoId.Value,
                    tituloNormalizado,
                    command.UrlAlvo,
                    command.ModeloIaUtilizado,
                    command.PromptOrigem,
                    command.Passos,
                    agora,
                    ct);

                planoTesteId = plano.Id;
                foreach (var passo in passosBanco)
                {
                    passoTesteIdPorNumero[passo.NumeroPasso] = passo.Id;
                }
            }

            int? commitGitId = await TentarRegistrarCommitGitAsync(projetoIdEfetivo, command.CommitInfo, agora, ct);

            var snapshotInicial = new LogsExecucaoSnapshotJson
            {
                Titulo = tituloNormalizado,
                UrlAlvo = command.UrlAlvo.Trim(),
                ResumoExecucao = "Execução iniciada.",
                FocoTeste = NormalizarOpcional(command.FocoTeste) ?? "Caminho Feliz",
                Impacto = NormalizarOpcional(command.Impacto) ?? "Médio",
                ArquivosAlterados = command.ArquivosAlterados?.ToList() ?? new List<string>(),
                PreCondicoes = command.PreCondicoes?.ToList() ?? new List<string>(),
                CriteriosMinimosAceitacao = command.CriteriosMinimosAceitacao?.ToList() ?? new List<string>(),
                MatrizRastreabilidade = command.MatrizRastreabilidade?.ToList() ?? new List<RequisitoDto>(),
                CommitInfo = command.CommitInfo,
                PassosExtras = command.Passos.Select((p, idx) => new PassoExtraJson
                {
                    NumeroPasso = (short)(idx + 1),
                    Codigo = p.ObterCodigo(idx + 1),
                    Titulo = p.ObterTituloNormalizado(idx + 1),
                    Tipo = "Funcional",
                    Acao = p.ObterAcaoNormalizada(),
                    Alvo = p.Alvo,
                    DadosTeste = p.DadosTeste,
                    Descricao = p.Descricao,
                    ResultadoEsperado = p.ResultadoEsperado,
                    CriterioMinimo = p.CriterioMinimo
                }).ToList()
            };

            var execucao = new TbExecucoesTeste
            {
                PlanoTesteId = planoTesteId,
                CommitGitId = commitGitId,
                IniciadoEm = agora,
                StatusExecucao = TpStatusExecucao.PENDENTE,
                StatusDod = TpStatusDod.PENDENTE,
                LogsBrutos = JsonSerializer.Serialize(snapshotInicial, JsonOpts)
            };

            _context.TbExecucoesTestes.Add(execucao);
            await _context.SaveChangesAsync(ct);

            var passosExecucao = command.Passos.Select((_, idx) =>
            {
                var numero = (short)(idx + 1);
                passoTesteIdPorNumero.TryGetValue(numero, out var passoTesteId);
                return new TbPassosExecucao
                {
                    ExecucaoTesteId = execucao.Id,
                    PassoTesteId = passoTesteId > 0 ? passoTesteId : null,
                    NumeroPasso = numero,
                    StatusPasso = TpStatusPasso.PENDENTE,
                    DuracaoMs = 0,
                    TimestampRelativoMs = 0
                };
            }).ToList();

            if (passosExecucao.Count > 0)
            {
                _context.TbPassosExecucaos.AddRange(passosExecucao);
                await _context.SaveChangesAsync(ct);
            }

            var detalhesAuditoria = JsonSerializer.Serialize(new
            {
                execucaoId = execucao.Id,
                planoTesteId,
                projetoId = projetoIdEfetivo,
                commitGitId,
                titulo = tituloNormalizado,
                urlAlvo = command.UrlAlvo.Trim(),
                modo = command.ModoExecucao,
                cargo = autor?.Cargo ?? "ANONIMO"
            }, JsonOpts);

            _context.TbLogsAuditoria.Add(new TbLogsAuditorium
            {
                CriadoEm = agora,
                UsuarioId = autor?.Id,
                EnderecoIp = command.EnderecoIp,
                NomeAcao = AcaoExecucao,
                RecursoAfetado = FormatarRecursoExecucao(execucao.Id),
                AgenteUsuario = NormalizarOpcional(command.AgenteUsuario),
                DadosDetalhesJson = detalhesAuditoria
            });

            await _context.SaveChangesAsync(ct);

            return new ExecucaoInicialCriada
            {
                ExecucaoId = execucao.Id,
                PlanoTesteId = planoTesteId,
                ProjetoId = projetoIdEfetivo,
                ProjetoNome = projetoNome,
                ExecutadoPor = autor,
                PassoTesteIdPorNumero = passoTesteIdPorNumero
            };
        }

        private async Task<(TbPlanosTeste Plano, List<TbPassosTeste> Passos)> CriarPlanoEPassosAsync(
            int projetoId,
            string tituloNormalizado,
            string urlAlvo,
            string? modeloIa,
            string? promptOrigem,
            List<PassoTesteDto> passos,
            DateTime agora,
            CancellationToken ct)
        {
            var plano = new TbPlanosTeste
            {
                ProjetoId = projetoId,
                Titulo = tituloNormalizado,
                UrlAlvo = urlAlvo.Trim(),
                ModeloIaUtilizado = modeloIa,
                PromptOrigem = promptOrigem,
                CriadoEm = agora
            };

            _context.TbPlanosTestes.Add(plano);
            await _context.SaveChangesAsync(ct);

            var passosBanco = passos.Select((p, idx) =>
            {
                var numero = (short)(idx + 1);
                return new TbPassosTeste
                {
                    PlanoTesteId = plano.Id,
                    NumeroPasso = numero,
                    TipoTeste = TpTipoTeste.FUNCIONAL,
                    EhCriterioCriticoDod = p.CriterioMinimo,
                    EhSeletorEstrito = false,
                    CodigoIdentificador = p.ObterCodigo(numero),
                    TituloPasso = p.ObterTituloNormalizado(numero),
                    AcaoExecucao = ResolverAcaoExecucao(p),
                    ResultadoEsperado = NormalizarOpcional(p.ResultadoEsperado)
                };
            }).ToList();

            if (passosBanco.Count > 0)
            {
                _context.TbPassosTestes.AddRange(passosBanco);
                await _context.SaveChangesAsync(ct);
            }

            return (plano, passosBanco);
        }

        private async Task<int?> TentarRegistrarCommitGitAsync(
            int? projetoId,
            GitHubCommitInfoDto? commitInfo,
            DateTime agora,
            CancellationToken ct)
        {
            if (!projetoId.HasValue || commitInfo == null || string.IsNullOrWhiteSpace(commitInfo.HashCommit))
            {
                return null;
            }

            var repo = await _context.TbRepositoriosGits
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.ProjetoId == projetoId.Value && r.EstaAtivo, ct);

            if (repo == null) return null;

            var hashNormalizado = NormalizarHashCommit(commitInfo.HashCommit);
            var existente = await _context.TbCommitsGits
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.RepositorioId == repo.Id && c.HashCommit == hashNormalizado, ct);

            if (existente != null) return existente.Id;

            var novoCommit = new TbCommitsGit
            {
                RepositorioId = repo.Id,
                HashCommit = hashNormalizado,
                NomeBranch = string.IsNullOrWhiteSpace(commitInfo.NomeBranch) ? "main" : commitInfo.NomeBranch.Trim(),
                NomeAutor = string.IsNullOrWhiteSpace(commitInfo.NomeAutor) ? "github" : commitInfo.NomeAutor.Trim(),
                Mensagem = string.IsNullOrWhiteSpace(commitInfo.Mensagem) ? $"Commit {hashNormalizado}" : commitInfo.Mensagem.Trim(),
                DataCommit = agora
            };

            _context.TbCommitsGits.Add(novoCommit);
            await _context.SaveChangesAsync(ct);
            return novoCommit.Id;
        }

        public async Task AtualizarPassoExecucaoAsync(
            AtualizarPassoExecucaoDbCommand command,
            CancellationToken ct = default)
        {
            var passoBanco = await _context.TbPassosExecucaos
                .FirstOrDefaultAsync(
                    p => p.ExecucaoTesteId == command.ExecucaoId && p.NumeroPasso == command.NumeroPasso,
                    ct);

            if (passoBanco == null) return;

            passoBanco.StatusPasso = command.StatusPasso;
            passoBanco.DuracaoMs = Math.Max(0, command.DuracaoMs);
            passoBanco.TimestampRelativoMs = Math.Max(0, command.TimestampRelativoMs);
            passoBanco.CaminhoCapturaTela = command.CaminhoCapturaTela;
            passoBanco.DetalhesErro = command.DetalhesErro;

            await _context.SaveChangesAsync(ct);
        }

        public async Task<string> FinalizarExecucaoAsync(
            FinalizarExecucaoDbCommand command,
            CancellationToken ct = default)
        {
            var pendentes = await _context.TbPassosExecucaos
                .Where(p => p.ExecucaoTesteId == command.ExecucaoId &&
                            (p.StatusPasso == TpStatusPasso.PENDENTE || p.StatusPasso == TpStatusPasso.EXECUTANDO))
                .ToListAsync(ct);

            if (pendentes.Count > 0)
            {
                foreach (var pendente in pendentes)
                {
                    pendente.StatusPasso = TpStatusPasso.FALHO;
                    pendente.DetalhesErro ??= command.Relatorio.ResumoExecucao;
                }

                await _context.SaveChangesAsync(ct);
            }

            if (command.Midias.Count > 0)
            {
                var existentes = await _context.TbMidiasExecucaos
                    .AsNoTracking()
                    .Where(m => m.ExecucaoTesteId == command.ExecucaoId)
                    .Select(m => m.CaminhoArmazenamento)
                    .ToListAsync(ct);

                var setExistentes = existentes.ToHashSet(StringComparer.OrdinalIgnoreCase);
                var expiraEm = DateTime.UtcNow.AddDays(30);

                var novasMidias = command.Midias
                    .Where(m => !string.IsNullOrWhiteSpace(m.CaminhoArmazenamento) &&
                                !setExistentes.Contains(m.CaminhoArmazenamento))
                    .Select(m => new TbMidiasExecucao
                    {
                        ExecucaoTesteId = command.ExecucaoId,
                        TipoMidia = m.TipoMidia,
                        CaminhoArmazenamento = m.CaminhoArmazenamento,
                        TamanhoBytes = Math.Max(0, m.TamanhoBytes),
                        ExpiraEm = expiraEm,
                        EstaExpurgado = false
                    })
                    .ToList();

                if (novasMidias.Count > 0)
                {
                    _context.TbMidiasExecucaos.AddRange(novasMidias);
                    await _context.SaveChangesAsync(ct);
                }
            }

            if (!string.IsNullOrWhiteSpace(command.VideoBase64Backup))
            {
                await SalvarVideoBase64BackupAsync(command.ExecucaoId, command.VideoBase64Backup, ct);
            }

            var snapshotJson = JsonSerializer.Serialize(new LogsExecucaoSnapshotJson
            {
                Titulo = command.Relatorio.Titulo,
                UrlAlvo = command.Relatorio.UrlAlvo,
                ResumoExecucao = command.Relatorio.ResumoExecucao,
                DuracaoTotalMs = command.Relatorio.DuracaoTotalMs,
                FocoTeste = command.Relatorio.FocoTeste,
                Impacto = command.Relatorio.Impacto,
                ArquivosAlterados = command.Relatorio.ArquivosAlterados,
                PreCondicoes = command.Relatorio.PreCondicoes,
                CriteriosMinimosAceitacao = command.Relatorio.CriteriosMinimosAceitacao,
                MatrizRastreabilidade = command.Relatorio.MatrizRastreabilidade,
                CommitInfo = command.Relatorio.CommitInfo,
                Logs = command.Relatorio.Logs.ToList(),
                PassosExtras = command.Relatorio.Passos.Select((p, idx) => new PassoExtraJson
                {
                    NumeroPasso = (short)(idx + 1),
                    Codigo = p.Codigo,
                    Titulo = p.Titulo,
                    Tipo = p.Tipo,
                    Acao = p.Acao,
                    Alvo = p.Alvo,
                    DadosTeste = p.DadosTeste,
                    Descricao = p.Descricao,
                    ResultadoEsperado = p.ResultadoEsperado,
                    CriterioMinimo = p.CriterioMinimo,
                    Diagnostico = p.Diagnostico,
                    ScreenshotAntesUrl = p.ScreenshotAntesUrl,
                    ScreenshotDepoisUrl = p.ScreenshotDepoisUrl,
                    Acoes = p.Acoes
                }).ToList()
            }, JsonOpts);

            // Usa ExecuteUpdateAsync para gravar logs sem sobrescrever contadores/status calculados pela trigger trg_sincronizar_metricas_execucao
            await _context.TbExecucoesTestes
                .Where(e => e.Id == command.ExecucaoId)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.LogsBrutos, snapshotJson), ct);

            var estadoAtual = await _context.TbExecucoesTestes
                .AsNoTracking()
                .Where(e => e.Id == command.ExecucaoId)
                .Select(e => new { e.StatusExecucao, e.StatusDod, e.FinalizadoEm })
                .FirstOrDefaultAsync(ct);

            if (estadoAtual != null &&
                (estadoAtual.StatusExecucao == TpStatusExecucao.PENDENTE ||
                 estadoAtual.StatusExecucao == TpStatusExecucao.EXECUTANDO ||
                 estadoAtual.FinalizadoEm == null))
            {
                var statusFallback = command.Relatorio.StatusGeral == "Falho"
                    ? TpStatusExecucao.FALHO
                    : TpStatusExecucao.APROVADO;

                await _context.TbExecucoesTestes
                    .Where(e => e.Id == command.ExecucaoId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(e => e.StatusExecucao, statusFallback)
                        .SetProperty(e => e.FinalizadoEm, command.Relatorio.FinalizadoEm ?? DateTime.UtcNow), ct);
            }

            return estadoAtual?.StatusDod.ToString() ?? "PENDENTE";
        }

        public async Task<int> RecuperarExecucoesOrfasStartupAsync(CancellationToken ct = default)
        {
            var orfas = await _context.TbExecucoesTestes
                .AsNoTracking()
                .Where(e => e.StatusExecucao == TpStatusExecucao.PENDENTE ||
                            e.StatusExecucao == TpStatusExecucao.EXECUTANDO)
                .Select(e => e.Id)
                .ToListAsync(ct);

            if (orfas.Count == 0) return 0;

            await _context.TbPassosExecucaos
                .Where(p => orfas.Contains(p.ExecucaoTesteId) &&
                            (p.StatusPasso == TpStatusPasso.PENDENTE || p.StatusPasso == TpStatusPasso.EXECUTANDO))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.StatusPasso, TpStatusPasso.FALHO)
                    .SetProperty(p => p.DetalhesErro, "Execução interrompida por reinício do servidor."), ct);

            var agora = DateTime.UtcNow;
            await _context.TbExecucoesTestes
                .Where(e => orfas.Contains(e.Id))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.StatusExecucao, TpStatusExecucao.ABORTADO_TIMEOUT)
                    .SetProperty(e => e.FinalizadoEm, agora), ct);

            return orfas.Count;
        }

        private const string AcaoBackupVideo = "MIDIA_VIDEO_BACKUP";

        public async Task<string?> ObterVideoBase64BackupAsync(int execucaoId, CancellationToken ct = default)
        {
            var recurso = $"{FormatarRecursoExecucao(execucaoId)}/video.webm";
            return await _context.TbLogsAuditoria
                .AsNoTracking()
                .Where(l => l.NomeAcao == AcaoBackupVideo &&
                            l.RecursoAfetado == recurso &&
                            l.AgenteUsuario != null)
                .OrderByDescending(l => l.Id)
                .Select(l => l.AgenteUsuario)
                .FirstOrDefaultAsync(ct);
        }

        public async Task SalvarVideoBase64BackupAsync(int execucaoId, string videoBase64, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(videoBase64)) return;

            try
            {
                var recurso = $"{FormatarRecursoExecucao(execucaoId)}/video.webm";
                var existente = await _context.TbLogsAuditoria
                    .Where(l => l.NomeAcao == AcaoBackupVideo && l.RecursoAfetado == recurso)
                    .OrderByDescending(l => l.Id)
                    .FirstOrDefaultAsync(ct);

                if (existente != null)
                {
                    existente.AgenteUsuario = videoBase64;
                    existente.CriadoEm = DateTime.UtcNow;
                }
                else
                {
                    _context.TbLogsAuditoria.Add(new TbLogsAuditorium
                    {
                        CriadoEm = DateTime.UtcNow,
                        UsuarioId = null,
                        EnderecoIp = System.Net.IPAddress.Loopback,
                        NomeAcao = AcaoBackupVideo,
                        RecursoAfetado = recurso,
                        AgenteUsuario = videoBase64,
                        DadosDetalhesJson = JsonSerializer.Serialize(new { execucaoId, tipo = "video/webm" }, JsonOpts)
                    });
                }

                await _context.SaveChangesAsync(ct);
            }
            catch
            {
                // Falha opcional de backup de mídia não deve interromper o fluxo principal
            }
        }

        public async Task<List<ExecucaoResumoDto>> ListarExecucoesAsync(
            int? projetoId,
            Guid? usuarioId,
            CancellationToken ct = default)
        {
            var query = _context.TbExecucoesTestes
                .AsNoTracking()
                .Include(e => e.PlanoTeste)
                    .ThenInclude(p => p!.Projeto)
                .AsQueryable();

            if (projetoId.HasValue && projetoId.Value > 0)
            {
                query = query.Where(e => e.PlanoTeste != null && e.PlanoTeste.ProjetoId == projetoId.Value);
            }

            var execucoes = await query
                .OrderByDescending(e => e.IniciadoEm)
                .ToListAsync(ct);

            if (execucoes.Count == 0)
            {
                return new List<ExecucaoResumoDto>();
            }

            var ids = execucoes.Select(e => e.Id).ToList();
            var recursos = ids.Select(FormatarRecursoExecucao).ToList();

            var midiasVideoLista = await _context.TbMidiasExecucaos
                .AsNoTracking()
                .Where(m => ids.Contains(m.ExecucaoTesteId) &&
                            m.TipoMidia == TpTipoMidia.VIDEO_WEBM &&
                            !m.EstaExpurgado)
                .OrderByDescending(m => m.Id)
                .ToListAsync(ct);

            var midiasVideo = midiasVideoLista
                .GroupBy(m => m.ExecucaoTesteId)
                .ToDictionary(g => g.Key, g => g.First().CaminhoArmazenamento);

            var logsAuditoria = await _context.TbLogsAuditoria
                .AsNoTracking()
                .Include(l => l.Usuario)
                    .ThenInclude(u => u!.Perfil)
                .Where(l => l.NomeAcao == AcaoExecucao && recursos.Contains(l.RecursoAfetado))
                .OrderByDescending(l => l.CriadoEm)
                .ToListAsync(ct);

            var autorPorRecurso = logsAuditoria
                .GroupBy(l => l.RecursoAfetado)
                .ToDictionary(g => g.Key, g => g.First().Usuario);

            var avaliacoesLista = await _context.TbAvaliacoesDods
                .AsNoTracking()
                .Include(a => a.AvaliadoPorUsuario)
                    .ThenInclude(u => u.Perfil)
                .Where(a => ids.Contains(a.ExecucaoTesteId))
                .OrderByDescending(a => a.AssinadoEm)
                .ToListAsync(ct);

            var avaliacaoPorExecucao = avaliacoesLista
                .GroupBy(a => a.ExecucaoTesteId)
                .ToDictionary(g => g.Key, g => MapearAvaliacaoDod(g.First()));

            var resultado = new List<ExecucaoResumoDto>(execucoes.Count);

            foreach (var e in execucoes)
            {
                autorPorRecurso.TryGetValue(FormatarRecursoExecucao(e.Id), out var usuarioAutor);

                if (usuarioId.HasValue && usuarioAutor?.Id != usuarioId.Value)
                {
                    continue;
                }

                var snapshot = DeserializarSnapshot(e.LogsBrutos);
                var totalPassos = e.TotalPassos ?? (short)(e.PassosAprovados + e.PassosFalhos + e.PassosAutoCurados + e.PassosIgnorados);
                var statusGeral = MapearStatusGeral(e.StatusExecucao, e.StatusDod);
                var conformidade = totalPassos > 0
                    ? (int)Math.Round(e.PassosAprovados * 100.0 / totalPassos)
                    : 0;
                var duracaoMs = snapshot?.DuracaoTotalMs ?? CalcularDuracaoMs(e.IniciadoEm, e.FinalizadoEm);
                var duracaoSeg = Math.Max(0.0, Math.Round(duracaoMs / 1000.0, 1));
                var autorMapeado = usuarioAutor == null ? null : MapearAutor(usuarioAutor);
                var nomeAutor = !string.IsNullOrWhiteSpace(autorMapeado?.Nome)
                    ? autorMapeado.Nome
                    : (!string.IsNullOrWhiteSpace(snapshot?.CommitInfo?.NomeAutor)
                        ? snapshot.CommitInfo.NomeAutor
                        : "Execução Automatizada");
                var (dataStr, horaStr, dataHoraStr) = FormatarDataHoraBrasilia(e.IniciadoEm);

                resultado.Add(new ExecucaoResumoDto
                {
                    ExecucaoId = e.Id,
                    PlanoTesteId = e.PlanoTesteId,
                    ProjetoId = e.PlanoTeste?.ProjetoId,
                    ProjetoNome = e.PlanoTeste?.Projeto?.Nome,
                    Titulo = e.PlanoTeste?.Titulo ?? snapshot?.Titulo ?? $"Execução E2E #{e.Id}",
                    UrlAlvo = e.PlanoTeste?.UrlAlvo ?? snapshot?.UrlAlvo ?? string.Empty,
                    StatusGeral = statusGeral,
                    StatusDod = e.StatusDod.ToString(),
                    CriteriosMinimosAtingidos = e.StatusDod is not TpStatusDod.IMPEDITIVO_BLOCKER and not TpStatusDod.REPROVADO_POR_QA,
                    ConformidadePercentual = conformidade,
                    TaxaSucessoTexto = $"{conformidade}% ({e.PassosAprovados}/{totalPassos})",
                    FocoTeste = snapshot?.FocoTeste,
                    Impacto = snapshot?.Impacto,
                    IniciadoEm = e.IniciadoEm,
                    FinalizadoEm = e.FinalizadoEm,
                    DataExecucao = dataStr,
                    HoraExecucao = horaStr,
                    DataHoraExecucaoFormatada = dataHoraStr,
                    DuracaoTotalMs = duracaoMs,
                    DuracaoFormatada = $"{duracaoSeg.ToString("0.0", CultureInfo.InvariantCulture)}s",
                    TotalPassos = totalPassos,
                    PassosAprovados = e.PassosAprovados,
                    PassosFalhos = e.PassosFalhos,
                    ExecutadoPorNome = nomeAutor,
                    ExecutadoPorCargo = autorMapeado?.Cargo ?? string.Empty,
                    ExecutadoPor = autorMapeado,
                    AvaliacaoDod = avaliacaoPorExecucao.GetValueOrDefault(e.Id),
                    LiveUrl = $"/api/Playwright/execucoes/{e.Id}/live",
                    VideoUrl = midiasVideo.TryGetValue(e.Id, out var caminhoVideo) ? caminhoVideo : null,
                    RelatorioUrl = $"/api/Playwright/execucoes/{e.Id}/relatorio",
                    ExportarRelatorioUrl = $"/api/Playwright/execucoes/{e.Id}/relatorio/exportar"
                });
            }

            return resultado;
        }

        public async Task<RelatorioExecucaoMcpDto?> ObterExecucaoDetalhadaAsync(
            int execucaoId,
            CancellationToken ct = default)
        {
            var e = await _context.TbExecucoesTestes
                .AsNoTracking()
                .Include(x => x.PlanoTeste)
                    .ThenInclude(p => p!.Projeto)
                .Include(x => x.TbPassosExecucaos)
                    .ThenInclude(pe => pe.PassoTeste)
                .Include(x => x.TbMidiasExecucaos)
                .Include(x => x.TbAvaliacoesDods)
                    .ThenInclude(a => a.AvaliadoPorUsuario)
                        .ThenInclude(u => u.Perfil)
                .FirstOrDefaultAsync(x => x.Id == execucaoId, ct);

            if (e == null) return null;

            var recurso = FormatarRecursoExecucao(e.Id);
            var logAutor = await _context.TbLogsAuditoria
                .AsNoTracking()
                .Include(l => l.Usuario)
                    .ThenInclude(u => u!.Perfil)
                .Where(l => l.NomeAcao == AcaoExecucao && l.RecursoAfetado == recurso)
                .OrderByDescending(l => l.CriadoEm)
                .FirstOrDefaultAsync(ct);

            var snapshot = DeserializarSnapshot(e.LogsBrutos);
            var extrasPorNumero = snapshot?.PassosExtras.ToDictionary(p => p.NumeroPasso)
                                  ?? new Dictionary<short, PassoExtraJson>();

            var passos = e.TbPassosExecucaos
                .OrderBy(p => p.NumeroPasso)
                .Select(pe =>
                {
                    extrasPorNumero.TryGetValue(pe.NumeroPasso, out var extra);
                    var critMinimo = pe.PassoTeste?.EhCriterioCriticoDod ?? extra?.CriterioMinimo ?? true;

                    return new ResultadoPassoMcpDto
                    {
                        Id = pe.PassoTesteId ?? pe.Id,
                        Codigo = pe.PassoTeste?.CodigoIdentificador ?? extra?.Codigo ?? $"TC-{pe.NumeroPasso:D2}",
                        Titulo = pe.PassoTeste?.TituloPasso ?? extra?.Titulo ?? $"Passo {pe.NumeroPasso}",
                        Tipo = pe.PassoTeste?.TipoTeste.ToString() ?? extra?.Tipo ?? "FUNCIONAL",
                        Acao = extra?.Acao,
                        Alvo = extra?.Alvo,
                        DadosTeste = extra?.DadosTeste,
                        Descricao = extra?.Descricao ?? pe.PassoTeste?.AcaoExecucao,
                        ResultadoEsperado = extra?.ResultadoEsperado ?? pe.PassoTeste?.ResultadoEsperado,
                        CriterioMinimo = critMinimo,
                        Status = MapearStatusPasso(pe.StatusPasso),
                        DuracaoMs = pe.DuracaoMs,
                        TimestampRelativoMs = pe.TimestampRelativoMs,
                        Diagnostico = extra?.Diagnostico ?? string.Empty,
                        Erro = pe.DetalhesErro,
                        ScreenshotAntesUrl = extra?.ScreenshotAntesUrl,
                        ScreenshotDepoisUrl = pe.CaminhoCapturaTela ?? extra?.ScreenshotDepoisUrl,
                        Acoes = extra?.Acoes ?? new List<RegistroAcaoMcpDto>()
                    };
                })
                .ToList();

            var avaliacao = e.TbAvaliacoesDods
                .OrderByDescending(a => a.AssinadoEm)
                .Select(MapearAvaliacaoDod)
                .FirstOrDefault();

            var videoUrl = e.TbMidiasExecucaos
                .FirstOrDefault(m => m.TipoMidia == TpTipoMidia.VIDEO_WEBM && !m.EstaExpurgado)
                ?.CaminhoArmazenamento;

            var minTotal = passos.Count(p => p.CriterioMinimo);
            var minAprovados = passos.Count(p => p.CriterioMinimo && p.Status == "Aprovado");
            var totalPassos = passos.Count > 0 ? passos.Count : (e.TotalPassos ?? 0);
            var conformidade = totalPassos > 0
                ? (int)Math.Round(e.PassosAprovados * 100.0 / totalPassos)
                : 0;

            return new RelatorioExecucaoMcpDto
            {
                ExecucaoId = e.Id,
                PlanoTesteId = e.PlanoTesteId,
                ProjetoId = e.PlanoTeste?.ProjetoId,
                ProjetoNome = e.PlanoTeste?.Projeto?.Nome,
                Titulo = e.PlanoTeste?.Titulo ?? snapshot?.Titulo ?? $"Execução E2E #{e.Id}",
                UrlAlvo = e.PlanoTeste?.UrlAlvo ?? snapshot?.UrlAlvo ?? string.Empty,
                StatusGeral = MapearStatusGeral(e.StatusExecucao, e.StatusDod),
                StatusDod = e.StatusDod.ToString(),
                CriteriosMinimosAtingidos = e.StatusDod is not TpStatusDod.IMPEDITIVO_BLOCKER and not TpStatusDod.REPROVADO_POR_QA,
                ConformidadePercentual = conformidade,
                FocoTeste = snapshot?.FocoTeste ?? "Caminho Feliz",
                Impacto = snapshot?.Impacto ?? "Médio",
                ArquivosAlterados = snapshot?.ArquivosAlterados ?? new List<string>(),
                PreCondicoes = snapshot?.PreCondicoes ?? new List<string>(),
                CriteriosMinimosAceitacao = snapshot?.CriteriosMinimosAceitacao ?? new List<string>(),
                MatrizRastreabilidade = snapshot?.MatrizRastreabilidade ?? new List<RequisitoDto>(),
                CommitInfo = snapshot?.CommitInfo,
                IniciadoEm = e.IniciadoEm,
                FinalizadoEm = e.FinalizadoEm,
                DuracaoTotalMs = snapshot?.DuracaoTotalMs ?? CalcularDuracaoMs(e.IniciadoEm, e.FinalizadoEm),
                TotalPassos = totalPassos,
                PassosAprovados = e.PassosAprovados,
                PassosFalhos = e.PassosFalhos,
                PassosCriterioMinimoTotal = minTotal,
                PassosCriterioMinimoAprovados = minAprovados,
                VideoUrl = videoUrl,
                LiveUrl = $"/api/Playwright/execucoes/{e.Id}/live",
                ResumoExecucao = snapshot?.ResumoExecucao ?? string.Empty,
                ExecutadoPor = logAutor?.Usuario == null ? null : MapearAutor(logAutor.Usuario),
                AvaliacaoDod = avaliacao,
                Logs = snapshot?.Logs ?? new List<string>(),
                Passos = passos
            };
        }

        public async Task<AvaliacaoDodDto> RegistrarAvaliacaoDodAsync(
            RegistrarAvaliacaoDodDbCommand command,
            CancellationToken ct = default)
        {
            var justificativa = (command.JustificativaTecnica ?? string.Empty).Trim();
            if (justificativa.Length < 20)
            {
                throw new DomainException("A justificativa técnica deve ter pelo menos 20 caracteres.");
            }

            var execucaoExiste = await _context.TbExecucoesTestes
                .AsNoTracking()
                .AnyAsync(e => e.Id == command.ExecucaoId, ct);

            if (!execucaoExiste)
            {
                throw new KeyNotFoundException($"Execução #{command.ExecucaoId} não encontrada.");
            }

            var avaliador = await _context.TbUsuarios
                .AsNoTracking()
                .Include(u => u.Perfil)
                .FirstOrDefaultAsync(u => u.Id == command.UsuarioId, ct)
                ?? throw new KeyNotFoundException($"Usuário com ID {command.UsuarioId} não encontrado.");

            if (avaliador.Perfil.Nome is not (TpPerfilUsuario.QA or TpPerfilUsuario.ADMIN))
            {
                throw new UnauthorizedAccessException("Apenas usuários com perfil QA ou ADMIN podem homologar ou reprovar o DoD.");
            }

            var agora = DateTime.UtcNow;
            var payloadAssinatura = $"{command.ExecucaoId}|{avaliador.Id}|{command.DecisaoParecer}|{agora:O}|{justificativa}";
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payloadAssinatura))).ToLowerInvariant();

            var entidade = new TbAvaliacoesDod
            {
                ExecucaoTesteId = command.ExecucaoId,
                AvaliadoPorUsuarioId = avaliador.Id,
                DecisaoParecer = command.DecisaoParecer,
                JustificativaTecnica = justificativa,
                HashAssinatura = hash,
                AssinadoEm = agora
            };

            _context.TbAvaliacoesDods.Add(entidade);
            _context.TbLogsAuditoria.Add(new TbLogsAuditorium
            {
                CriadoEm = agora,
                UsuarioId = avaliador.Id,
                EnderecoIp = command.EnderecoIp,
                NomeAcao = AcaoAvaliacaoDod,
                RecursoAfetado = FormatarRecursoExecucao(command.ExecucaoId),
                AgenteUsuario = NormalizarOpcional(command.AgenteUsuario),
                DadosDetalhesJson = JsonSerializer.Serialize(new
                {
                    execucaoId = command.ExecucaoId,
                    decisao = command.DecisaoParecer.ToString(),
                    cargo = avaliador.Perfil.Nome.ToString(),
                    hashAssinatura = hash
                }, JsonOpts)
            });

            await _context.SaveChangesAsync(ct);

            return new AvaliacaoDodDto
            {
                Id = entidade.Id,
                Decisao = entidade.DecisaoParecer.ToString(),
                JustificativaTecnica = entidade.JustificativaTecnica,
                HashAssinatura = entidade.HashAssinatura,
                AssinadoEm = entidade.AssinadoEm,
                AvaliadoPor = MapearAutor(avaliador)
            };
        }

        public async Task<List<PlanoListAllDto>> ListarPlanosAsync(int? projetoId, CancellationToken ct = default)
        {
            var query = _context.TbPlanosTestes
                .AsNoTracking()
                .Include(p => p.Projeto)
                .Include(p => p.TbPassosTestes)
                .AsQueryable();

            if (projetoId.HasValue && projetoId.Value > 0)
            {
                query = query.Where(p => p.ProjetoId == projetoId.Value);
            }

            var planos = await query
                .OrderByDescending(p => p.CriadoEm)
                .ToListAsync(ct);

            return planos.Select(MapearPlanoListAll).ToList();
        }

        public async Task<PlanoListAllDto?> ObterPlanoPorIdAsync(int planoId, CancellationToken ct = default)
        {
            var plano = await _context.TbPlanosTestes
                .AsNoTracking()
                .Include(p => p.Projeto)
                .Include(p => p.TbPassosTestes)
                .FirstOrDefaultAsync(p => p.Id == planoId, ct);

            return plano == null ? null : MapearPlanoListAll(plano);
        }

        private static PlanoListAllDto MapearPlanoListAll(TbPlanosTeste p)
        {
            var passosOrdenados = p.TbPassosTestes
                .OrderBy(s => s.NumeroPasso)
                .Select(s => new PassoPlanoResumoDto
                {
                    Id = s.Id,
                    NumeroPasso = s.NumeroPasso,
                    CodigoIdentificador = s.CodigoIdentificador,
                    TipoTeste = s.TipoTeste.ToString(),
                    TituloPasso = s.TituloPasso,
                    AcaoExecucao = s.AcaoExecucao,
                    ResultadoEsperado = s.ResultadoEsperado,
                    EhCriterioCriticoDod = s.EhCriterioCriticoDod
                })
                .ToList();

            return new PlanoListAllDto
            {
                Id = p.Id,
                ProjetoId = p.ProjetoId,
                ProjetoNome = p.Projeto?.Nome ?? string.Empty,
                Titulo = p.Titulo,
                UrlAlvo = p.UrlAlvo,
                ModeloIaUtilizado = p.ModeloIaUtilizado,
                PromptOrigem = p.PromptOrigem,
                CriadoEm = p.CriadoEm,
                TotalPassos = passosOrdenados.Count,
                Passos = passosOrdenados
            };
        }

        private static AutorExecucaoDto MapearAutor(TbUsuario u)
        {
            return new AutorExecucaoDto
            {
                Id = u.Id,
                Nome = u.Nome,
                Email = u.Email,
                Cargo = u.Perfil?.Nome.ToString() ?? string.Empty
            };
        }

        private static AvaliacaoDodDto MapearAvaliacaoDod(TbAvaliacoesDod a)
        {
            return new AvaliacaoDodDto
            {
                Id = a.Id,
                Decisao = a.DecisaoParecer.ToString(),
                JustificativaTecnica = a.JustificativaTecnica,
                HashAssinatura = a.HashAssinatura,
                AssinadoEm = a.AssinadoEm,
                AvaliadoPor = a.AvaliadoPorUsuario == null ? null : MapearAutor(a.AvaliadoPorUsuario)
            };
        }

        private static string FormatarRecursoExecucao(int execucaoId) => $"execucoes/{execucaoId}";

        private static string NormalizarTituloPlano(string? titulo)
        {
            var limpo = (titulo ?? string.Empty).Trim();
            if (limpo.Length < 3) limpo = "Execução E2E Automatizada";
            if (limpo.Length > 200) limpo = limpo[..200].TrimEnd();
            return limpo;
        }

        private static string NormalizarHashCommit(string sha)
        {
            var limpo = sha.Trim();
            if (limpo.Length < 7) return limpo.PadRight(7, '0');
            if (limpo.Length > 64) return limpo[..64];
            return limpo;
        }

        private static string ResolverAcaoExecucao(PassoTesteDto p)
        {
            if (!string.IsNullOrWhiteSpace(p.Descricao)) return p.Descricao.Trim();
            if (!string.IsNullOrWhiteSpace(p.Acao)) return p.Acao.Trim();
            return string.IsNullOrWhiteSpace(p.Titulo) ? "Executar verificação E2E" : p.Titulo.Trim();
        }

        private static string? NormalizarOpcional(string? valor) =>
            string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

        private static TpTipoTeste MapearTipoTeste(string? tipo)
        {
            if (string.IsNullOrWhiteSpace(tipo)) return TpTipoTeste.FUNCIONAL;

            var norm = RemoverAcentos(tipo.Trim().ToLowerInvariant());
            return norm switch
            {
                "regressao" => TpTipoTeste.REGRESSAO,
                "negativo" => TpTipoTeste.NEGATIVO,
                "borda" => TpTipoTeste.BORDA,
                "seguranca" => TpTipoTeste.SEGURANCA,
                _ => TpTipoTeste.FUNCIONAL
            };
        }

        private static string RemoverAcentos(string texto)
        {
            var normalized = texto.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(normalized.Length);
            foreach (var c in normalized)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        private static string MapearStatusGeral(TpStatusExecucao statusExecucao, TpStatusDod statusDod)
        {
            return statusExecucao switch
            {
                TpStatusExecucao.PENDENTE => "Pendente",
                TpStatusExecucao.EXECUTANDO => "Executando",
                TpStatusExecucao.APROVADO when statusDod == TpStatusDod.AVISO_DOD => "AprovadoComRessalvas",
                TpStatusExecucao.APROVADO => "Aprovado",
                _ => "Falho"
            };
        }

        private static string MapearStatusPasso(TpStatusPasso status)
        {
            return status switch
            {
                TpStatusPasso.APROVADO => "Aprovado",
                TpStatusPasso.APROVADO_COM_CURA => "Aprovado",
                TpStatusPasso.EXECUTANDO => "Executando",
                TpStatusPasso.PENDENTE => "Pendente",
                _ => "Falho"
            };
        }

        private static long CalcularDuracaoMs(DateTime inicio, DateTime? fim)
        {
            if (!fim.HasValue) return 0;
            return Math.Max(0, (long)(fim.Value - inicio).TotalMilliseconds);
        }

        private static (string Data, string Hora, string DataHora) FormatarDataHoraBrasilia(DateTime dataUtc)
        {
            TimeZoneInfo tz;
            try
            {
                tz = TimeZoneInfo.FindSystemTimeZoneById(
                    OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");
            }
            catch
            {
                tz = TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "Brasília", "Brasília");
            }

            var utc = dataUtc.Kind == DateTimeKind.Utc ? dataUtc : DateTime.SpecifyKind(dataUtc, DateTimeKind.Utc);
            var local = TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
            var dataStr = local.ToString("dd/MM/yyyy");
            var horaStr = local.ToString("HH:mm");
            return (dataStr, horaStr, $"{dataStr} às {horaStr}");
        }

        private static LogsExecucaoSnapshotJson? DeserializarSnapshot(string? logsBrutos)
        {
            if (string.IsNullOrWhiteSpace(logsBrutos)) return null;
            try
            {
                return JsonSerializer.Deserialize<LogsExecucaoSnapshotJson>(logsBrutos, JsonOpts);
            }
            catch
            {
                return null;
            }
        }

        private sealed class LogsExecucaoSnapshotJson
        {
            public string? Titulo { get; set; }
            public string? UrlAlvo { get; set; }
            public string? ResumoExecucao { get; set; }
            public long DuracaoTotalMs { get; set; }
            public string? FocoTeste { get; set; }
            public string? Impacto { get; set; }
            public List<string> ArquivosAlterados { get; set; } = new();
            public List<string> PreCondicoes { get; set; } = new();
            public List<string> CriteriosMinimosAceitacao { get; set; } = new();
            public List<RequisitoDto> MatrizRastreabilidade { get; set; } = new();
            public GitHubCommitInfoDto? CommitInfo { get; set; }
            public List<string> Logs { get; set; } = new();
            public List<PassoExtraJson> PassosExtras { get; set; } = new();
        }

        private sealed class PassoExtraJson
        {
            public short NumeroPasso { get; set; }
            public string Codigo { get; set; } = string.Empty;
            public string Titulo { get; set; } = string.Empty;
            public string Tipo { get; set; } = string.Empty;
            public string? Acao { get; set; }
            public string? Alvo { get; set; }
            public string? DadosTeste { get; set; }
            public string? Descricao { get; set; }
            public string? ResultadoEsperado { get; set; }
            public bool CriterioMinimo { get; set; }
            public string Diagnostico { get; set; } = string.Empty;
            public string? ScreenshotAntesUrl { get; set; }
            public string? ScreenshotDepoisUrl { get; set; }
            public List<RegistroAcaoMcpDto> Acoes { get; set; } = new();
        }
    }
}
