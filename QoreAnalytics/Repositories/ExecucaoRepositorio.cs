using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;
using QoreAnalytics.DTOs.PlaywrightDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Helpers;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Npgsql;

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
                .Include(u => u.TbProjetosUsuarios)
                    .ThenInclude(pu => pu.Projeto)
                        .ThenInclude(pr => pr.EmpresaNavigation)
                .FirstOrDefaultAsync(u => u.Id == usuarioId, ct);

            return usuario == null ? null : MapearAutor(usuario);
        }

        public async Task<AssinaturaPerfilDto?> ObterAssinaturaPerfilAsync(Guid usuarioId, CancellationToken ct = default)
        {
            await GarantirSchemaAtualizadoAsync(ct);

            var usuario = await _context.TbUsuarios
                .AsNoTracking()
                .Include(u => u.Perfil)
                .Include(u => u.TbProjetosUsuarios)
                    .ThenInclude(pu => pu.Projeto)
                        .ThenInclude(pr => pr.EmpresaNavigation)
                .FirstOrDefaultAsync(u => u.Id == usuarioId, ct);

            if (usuario == null) return null;

            string? assinaturaSalva = null;
            try
            {
                assinaturaSalva = await _context.Database
                    .SqlQueryRaw<string?>("SELECT assinatura_padrao AS \"Value\" FROM public.tb_usuarios WHERE id = {0}", usuarioId)
                    .FirstOrDefaultAsync(ct);
            }
            catch
            {
                // Coluna ainda não disponível
            }

            var cargo = usuario.Perfil?.Nome.ToString() ?? string.Empty;
            var autor = MapearAutor(usuario);
            return new AssinaturaPerfilDto
            {
                UsuarioId = usuario.Id,
                Nome = usuario.Nome,
                Email = usuario.Email,
                Cargo = cargo,
                EmpresaId = autor.EmpresaId,
                Empresa = autor.Empresa,
                AssinandoComoTexto = autor.AssinandoComoTexto,
                AssinaturaBase64 = NormalizarOpcional(assinaturaSalva)
            };
        }

        public async Task<AssinaturaPerfilDto> SalvarAssinaturaPadraoUsuarioAsync(
            Guid usuarioId,
            string? assinaturaBase64,
            CancellationToken ct = default)
        {
            await GarantirSchemaAtualizadoAsync(ct);

            var usuarioExiste = await _context.TbUsuarios
                .AsNoTracking()
                .AnyAsync(u => u.Id == usuarioId, ct);

            if (!usuarioExiste)
            {
                throw new KeyNotFoundException($"Usuário com ID {usuarioId} não encontrado.");
            }

            var assinaturaNormalizada = string.IsNullOrWhiteSpace(assinaturaBase64)
                ? null
                : NormalizarEValidarAssinaturaBase64(assinaturaBase64);

            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE public.tb_usuarios SET assinatura_padrao = {assinaturaNormalizada} WHERE id = {usuarioId}",
                ct);

            return (await ObterAssinaturaPerfilAsync(usuarioId, ct))!;
        }

        public async Task<PlanoListAllDto> SalvarPlanoRoteiroAsync(
            SalvarRoteiroDbCommand command,
            CancellationToken ct = default)
        {
            await GarantirSchemaAtualizadoAsync(ct);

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
                autor?.Id,
                agora,
                ct);

            var devsUnicos = (command.AssignedDevs ?? new List<DevAtribuidoDto>())
                .GroupBy(d => d.Id)
                .Select(g => g.First())
                .ToList();

            foreach (var dev in devsUnicos)
            {
                _context.TbPlanosDevs.Add(new TbPlanosDev
                {
                    PlanoTesteId = plano.Id,
                    UsuarioId = dev.Id,
                    AtribuidoEm = agora
                });
            }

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
                    cargo = autor?.Cargo ?? "ANONIMO",
                    assignedDevs = devsUnicos.Select(d => d.Id).ToList()
                }, JsonOpts)
            });

            await _context.SaveChangesAsync(ct);

            plano.TbPassosTestes = passosBanco;
            var dto = MapearPlanoListAll(plano);
            dto.ProjetoNome = projetoNome;
            dto.CriadoPor = autor;
            dto.AssignedDevs = devsUnicos;
            return dto;
        }

        public async Task<List<DevAtribuidoDto>> ObterDevsDoPlanoAsync(int planoTesteId, CancellationToken ct = default)
        {
            await GarantirSchemaAtualizadoAsync(ct);

            return await _context.TbPlanosDevs
                .AsNoTracking()
                .Include(pd => pd.Usuario)
                    .ThenInclude(u => u.Perfil)
                .Where(pd => pd.PlanoTesteId == planoTesteId && pd.Usuario.EstaAtivo)
                .OrderBy(pd => pd.Usuario.Nome)
                .Select(pd => new DevAtribuidoDto
                {
                    Id = pd.UsuarioId,
                    Nome = pd.Usuario.Nome,
                    Email = pd.Usuario.Email,
                    Cargo = pd.Usuario.Perfil != null ? pd.Usuario.Perfil.Nome.ToString() : "DEV"
                })
                .ToListAsync(ct);
        }

        public async Task<ExecucaoInicialCriada> CriarExecucaoInicialAsync(
            CriarExecucaoDbCommand command,
            CancellationToken ct = default)
        {
            await GarantirSchemaAtualizadoAsync(ct);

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
            AutorExecucaoDto? criadoPor = autor;
            var devsAtribuidos = (command.AssignedDevs ?? new List<DevAtribuidoDto>())
                .GroupBy(d => d.Id)
                .Select(g => g.First())
                .ToList();
            var passoTesteIdPorNumero = new Dictionary<int, int>();

            if (command.PlanoTesteId.HasValue && command.PlanoTesteId.Value > 0)
            {
                var planoExistente = await _context.TbPlanosTestes
                    .AsNoTracking()
                    .Include(p => p.Projeto)
                    .Include(p => p.CriadoPorUsuario)
                        .ThenInclude(u => u!.Perfil)
                    .Include(p => p.CriadoPorUsuario)
                        .ThenInclude(u => u!.TbProjetosUsuarios)
                            .ThenInclude(pu => pu.Projeto)
                                .ThenInclude(pr => pr.EmpresaNavigation)
                    .Include(p => p.TbPlanosDevs)
                        .ThenInclude(pd => pd.Usuario)
                            .ThenInclude(u => u.Perfil)
                    .Include(p => p.TbPassosTestes)
                    .FirstOrDefaultAsync(p => p.Id == command.PlanoTesteId.Value, ct)
                    ?? throw new KeyNotFoundException($"Plano de teste com ID {command.PlanoTesteId.Value} não foi encontrado.");

                planoTesteId = planoExistente.Id;
                projetoIdEfetivo = planoExistente.ProjetoId;
                projetoNome ??= planoExistente.Projeto?.Nome;
                if (planoExistente.CriadoPorUsuario != null)
                {
                    criadoPor = MapearAutor(planoExistente.CriadoPorUsuario);
                }

                if (devsAtribuidos.Count == 0 && planoExistente.TbPlanosDevs.Count > 0)
                {
                    devsAtribuidos = MapearDevsAtivos(planoExistente.TbPlanosDevs.Select(pd => pd.Usuario));
                }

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
                    autor?.Id,
                    agora,
                    ct);

                planoTesteId = plano.Id;
                foreach (var dev in devsAtribuidos)
                {
                    _context.TbPlanosDevs.Add(new TbPlanosDev
                    {
                        PlanoTesteId = plano.Id,
                        UsuarioId = dev.Id,
                        AtribuidoEm = agora
                    });
                }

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
                ExecutadoPorUsuarioId = autor?.Id,
                IniciadoEm = agora,
                StatusExecucao = TpStatusExecucao.PENDENTE,
                StatusDod = TpStatusDod.PENDENTE,
                LogsBrutos = JsonSerializer.Serialize(snapshotInicial, JsonOpts)
            };

            _context.TbExecucoesTestes.Add(execucao);
            await _context.SaveChangesAsync(ct);

            foreach (var dev in devsAtribuidos)
            {
                _context.TbExecucoesDevs.Add(new TbExecucoesDev
                {
                    ExecucaoTesteId = execucao.Id,
                    UsuarioId = dev.Id,
                    AtribuidoEm = agora
                });
            }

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
                cargo = autor?.Cargo ?? "ANONIMO",
                assignedDevs = devsAtribuidos.Select(d => d.Id).ToList()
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
                CriadoPor = criadoPor,
                ExecutadoPor = autor,
                AssignedDevs = devsAtribuidos,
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
            Guid? criadoPorUsuarioId,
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
                CriadoPorUsuarioId = criadoPorUsuarioId,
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
            await GarantirSchemaAtualizadoAsync(ct);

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

        private static readonly SemaphoreSlim _schemaLock = new(1, 1);
        private static volatile bool _schemaVerificado;

        private const string SqlMigracaoIdempotente = """
            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1
                    FROM information_schema.columns
                    WHERE table_schema = 'public'
                      AND table_name = 'tb_usuarios'
                      AND column_name = 'hash_senha'
                      AND data_type <> 'bytea'
                ) THEN
                    ALTER TABLE public.tb_usuarios
                        ALTER COLUMN hash_senha TYPE bytea USING convert_to(hash_senha, 'UTF8');
                END IF;
            END $$;

            ALTER TABLE public.tb_usuarios
                ADD COLUMN IF NOT EXISTS foto_caminho text NULL,
                ADD COLUMN IF NOT EXISTS assinatura_padrao text NULL;

            ALTER TABLE public.tb_repositorios_git
                ADD COLUMN IF NOT EXISTS hash_commit text NULL;

            ALTER TABLE public.tb_avaliacoes_dod
                ADD COLUMN IF NOT EXISTS assinatura_imagem text NULL,
                ADD COLUMN IF NOT EXISTS termo_aceito boolean NOT NULL DEFAULT true,
                ADD COLUMN IF NOT EXISTS endereco_ip inet NULL;

            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM pg_constraint WHERE conname = 'ck_avaliacoes_dod_termo_aceito'
                ) THEN
                    ALTER TABLE public.tb_avaliacoes_dod
                        ADD CONSTRAINT ck_avaliacoes_dod_termo_aceito CHECK (termo_aceito IS TRUE);
                END IF;
            END $$;

            CREATE INDEX IF NOT EXISTS idx_avaliacoes_dod_execucao_assinado
                ON public.tb_avaliacoes_dod (execucao_teste_id, assinado_em DESC);

            CREATE TABLE IF NOT EXISTS public.tb_empresas (
                id integer GENERATED ALWAYS AS IDENTITY,
                nome text NOT NULL,
                codigo text NOT NULL,
                criado_em timestamptz NOT NULL DEFAULT now(),
                CONSTRAINT pk_empresas PRIMARY KEY (id),
                CONSTRAINT ck_empresas_nome_tamanho CHECK (char_length(btrim(nome)) BETWEEN 2 AND 120)
            );

            CREATE UNIQUE INDEX IF NOT EXISTS uq_empresas_nome_normalizado
                ON public.tb_empresas (lower(btrim(nome)));

            CREATE UNIQUE INDEX IF NOT EXISTS uq_empresas_codigo
                ON public.tb_empresas (codigo);

            INSERT INTO public.tb_empresas (id, nome, codigo, criado_em)
            OVERRIDING SYSTEM VALUE
            VALUES
                (1, 'Alfa Soluções',   'ALFA_SOLUCOES',   TIMESTAMPTZ '2026-01-01 00:00:00+00'),
                (2, 'Beta Sistemas',   'BETA_SISTEMAS',   TIMESTAMPTZ '2026-01-01 00:00:00+00'),
                (3, 'Gama Tecnologia', 'GAMA_TECNOLOGIA', TIMESTAMPTZ '2026-01-01 00:00:00+00')
            ON CONFLICT (id) DO NOTHING;

            INSERT INTO public.tb_empresas (id, nome, codigo, criado_em)
            OVERRIDING SYSTEM VALUE
            SELECT DISTINCT ON ((dados_detalhes_json->>'Id')::integer)
                (dados_detalhes_json->>'Id')::integer,
                btrim(dados_detalhes_json->>'Nome'),
                COALESCE(NULLIF(dados_detalhes_json->>'Codigo', ''), upper(regexp_replace(btrim(dados_detalhes_json->>'Nome'), '[^A-Za-z0-9]+', '_', 'g'))),
                criado_em
            FROM public.tb_logs_auditoria
            WHERE nome_acao = 'EMPRESA_CADASTRO'
              AND dados_detalhes_json ? 'Id'
              AND (dados_detalhes_json->>'Id')::integer > 3
            ORDER BY (dados_detalhes_json->>'Id')::integer, id DESC
            ON CONFLICT (id) DO NOTHING;

            SELECT setval(
                pg_get_serial_sequence('public.tb_empresas', 'id'),
                COALESCE((SELECT MAX(id) FROM public.tb_empresas), 1),
                true
            );

            ALTER TABLE public.tb_projetos
                ADD COLUMN IF NOT EXISTS empresa_id integer NOT NULL DEFAULT 1,
                ADD COLUMN IF NOT EXISTS ativo boolean NOT NULL DEFAULT true;

            ALTER TABLE public.tb_projetos
                ALTER COLUMN url_alvo DROP NOT NULL;

            WITH meta_projetos AS (
                SELECT DISTINCT ON ((dados_detalhes_json->>'ProjetoId')::integer)
                    (dados_detalhes_json->>'ProjetoId')::integer AS projeto_id,
                    COALESCE((dados_detalhes_json->>'Empresa')::integer, 1) AS empresa_id,
                    COALESCE((dados_detalhes_json->>'Ativo')::boolean, true) AS ativo
                FROM public.tb_logs_auditoria
                WHERE nome_acao = 'PROJETO_META'
                  AND dados_detalhes_json ? 'ProjetoId'
                ORDER BY (dados_detalhes_json->>'ProjetoId')::integer, id DESC
            )
            UPDATE public.tb_projetos p
               SET empresa_id = CASE
                                    WHEN EXISTS (SELECT 1 FROM public.tb_empresas e WHERE e.id = m.empresa_id)
                                    THEN m.empresa_id
                                    ELSE 1
                                END,
                   ativo = m.ativo
              FROM meta_projetos m
             WHERE p.id = m.projeto_id;

            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM pg_constraint WHERE conname = 'fk_projetos_empresa'
                ) THEN
                    ALTER TABLE public.tb_projetos
                        ADD CONSTRAINT fk_projetos_empresa
                            FOREIGN KEY (empresa_id) REFERENCES public.tb_empresas(id) ON DELETE RESTRICT;
                END IF;
            END $$;

            CREATE INDEX IF NOT EXISTS idx_projetos_empresa_ativo
                ON public.tb_projetos (empresa_id, ativo);

            ALTER TABLE public.tb_midias_execucao
                ADD COLUMN IF NOT EXISTS conteudo_base64 text NULL;

            WITH video_backup AS (
                SELECT DISTINCT ON ((dados_detalhes_json->>'execucaoId')::integer)
                    (dados_detalhes_json->>'execucaoId')::integer AS execucao_id,
                    agente_usuario AS video_base64
                FROM public.tb_logs_auditoria
                WHERE nome_acao = 'MIDIA_VIDEO_BACKUP'
                  AND dados_detalhes_json ? 'execucaoId'
                  AND agente_usuario IS NOT NULL
                ORDER BY (dados_detalhes_json->>'execucaoId')::integer, id DESC
            )
            UPDATE public.tb_midias_execucao m
               SET conteudo_base64 = vb.video_base64
              FROM video_backup vb
             WHERE m.execucao_teste_id = vb.execucao_id
               AND m.tipo_midia = 'VIDEO_WEBM'
               AND m.conteudo_base64 IS NULL;

            DELETE FROM public.tb_logs_auditoria
            WHERE nome_acao IN ('EMPRESA_CADASTRO', 'PROJETO_META', 'MIDIA_VIDEO_BACKUP');

            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'public' AND table_name = 'tb_usuarios' AND column_name = 'empresa'
                ) THEN
                    ALTER TABLE public.tb_usuarios ALTER COLUMN empresa DROP NOT NULL;
                END IF;
            END $$;

            DROP INDEX IF EXISTS public.uq_projetos_usuarios_usuario_unico;

            DELETE FROM public.tb_projetos_usuarios a
            USING public.tb_projetos_usuarios b,
                  public.tb_usuarios u,
                  public.tb_perfis p
            WHERE a.usuario_id = b.usuario_id
              AND u.id = a.usuario_id
              AND p.id = u.perfil_id
              AND p.nome::text = 'DEV'
              AND (a.atribuido_em < b.atribuido_em
                   OR (a.atribuido_em = b.atribuido_em AND a.projeto_id < b.projeto_id));

            CREATE OR REPLACE FUNCTION public.fn_validar_vinculo_projeto_usuario()
            RETURNS trigger
            LANGUAGE plpgsql
            AS $$
            DECLARE
                v_perfil text;
            BEGIN
                SELECT p.nome::text
                  INTO v_perfil
                  FROM public.tb_usuarios u
                  INNER JOIN public.tb_perfis p ON p.id = u.perfil_id
                 WHERE u.id = NEW.usuario_id;

                IF v_perfil = 'DEV' THEN
                    PERFORM pg_advisory_xact_lock(hashtext('tb_pu_' || NEW.usuario_id::text));

                    IF EXISTS (
                        SELECT 1
                          FROM public.tb_projetos_usuarios pu
                         WHERE pu.usuario_id = NEW.usuario_id
                           AND pu.projeto_id <> NEW.projeto_id
                    ) THEN
                        RAISE EXCEPTION 'Usuário DEV (%) só pode estar vinculado a um único projeto.', NEW.usuario_id
                            USING ERRCODE = '23514';
                    END IF;
                END IF;

                RETURN NEW;
            END;
            $$;

            DROP TRIGGER IF EXISTS trg_validar_vinculo_projeto_usuario ON public.tb_projetos_usuarios;
            CREATE TRIGGER trg_validar_vinculo_projeto_usuario
                BEFORE INSERT OR UPDATE ON public.tb_projetos_usuarios
                FOR EACH ROW
                EXECUTE FUNCTION public.fn_validar_vinculo_projeto_usuario();

            ALTER TABLE public.tb_planos_teste
                ADD COLUMN IF NOT EXISTS criado_por_usuario_id uuid NULL;

            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM pg_constraint WHERE conname = 'fk_planos_teste_criado_por'
                ) THEN
                    ALTER TABLE public.tb_planos_teste
                        ADD CONSTRAINT fk_planos_teste_criado_por
                            FOREIGN KEY (criado_por_usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE SET NULL;
                END IF;
            END $$;

            CREATE INDEX IF NOT EXISTS idx_planos_teste_criado_por
                ON public.tb_planos_teste (criado_por_usuario_id);

            ALTER TABLE public.tb_execucoes_teste
                ADD COLUMN IF NOT EXISTS executado_por_usuario_id uuid NULL;

            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM pg_constraint WHERE conname = 'fk_execucoes_teste_executado_por'
                ) THEN
                    ALTER TABLE public.tb_execucoes_teste
                        ADD CONSTRAINT fk_execucoes_teste_executado_por
                            FOREIGN KEY (executado_por_usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE SET NULL;
                END IF;
            END $$;

            CREATE INDEX IF NOT EXISTS idx_execucoes_teste_executado_por
                ON public.tb_execucoes_teste (executado_por_usuario_id);

            CREATE TABLE IF NOT EXISTS public.tb_planos_devs (
                plano_teste_id integer NOT NULL,
                usuario_id uuid NOT NULL,
                atribuido_em timestamp with time zone NOT NULL DEFAULT now(),
                CONSTRAINT pk_planos_devs PRIMARY KEY (plano_teste_id, usuario_id),
                CONSTRAINT fk_planos_devs_plano FOREIGN KEY (plano_teste_id) REFERENCES public.tb_planos_teste(id) ON DELETE CASCADE,
                CONSTRAINT fk_planos_devs_usuario FOREIGN KEY (usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS idx_planos_devs_usuario_id
                ON public.tb_planos_devs (usuario_id);

            CREATE TABLE IF NOT EXISTS public.tb_execucoes_devs (
                execucao_teste_id integer NOT NULL,
                usuario_id uuid NOT NULL,
                atribuido_em timestamp with time zone NOT NULL DEFAULT now(),
                CONSTRAINT pk_execucoes_devs PRIMARY KEY (execucao_teste_id, usuario_id),
                CONSTRAINT fk_execucoes_devs_execucao FOREIGN KEY (execucao_teste_id) REFERENCES public.tb_execucoes_teste(id) ON DELETE CASCADE,
                CONSTRAINT fk_execucoes_devs_usuario FOREIGN KEY (usuario_id) REFERENCES public.tb_usuarios(id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS idx_execucoes_devs_usuario_id
                ON public.tb_execucoes_devs (usuario_id);

            WITH autores_execucao AS (
                SELECT DISTINCT ON (recurso_afetado)
                    substring(recurso_afetado FROM '^execucoes/([0-9]+)$')::integer AS execucao_id,
                    usuario_id
                FROM public.tb_logs_auditoria
                WHERE nome_acao = 'EXECUTAR_TESTE'
                  AND usuario_id IS NOT NULL
                  AND recurso_afetado ~ '^execucoes/[0-9]+$'
                ORDER BY recurso_afetado, criado_em DESC
            )
            UPDATE public.tb_execucoes_teste e
               SET executado_por_usuario_id = a.usuario_id
              FROM autores_execucao a
             WHERE e.id = a.execucao_id
               AND e.executado_por_usuario_id IS NULL;

            WITH autores_plano AS (
                SELECT DISTINCT ON (recurso_afetado)
                    substring(recurso_afetado FROM '^planos/([0-9]+)$')::integer AS plano_id,
                    usuario_id
                FROM public.tb_logs_auditoria
                WHERE nome_acao = 'SALVAR_ROTEIRO'
                  AND usuario_id IS NOT NULL
                  AND recurso_afetado ~ '^planos/[0-9]+$'
                ORDER BY recurso_afetado, criado_em DESC
            )
            UPDATE public.tb_planos_teste p
               SET criado_por_usuario_id = a.usuario_id
              FROM autores_plano a
             WHERE p.id = a.plano_id
               AND p.criado_por_usuario_id IS NULL;

            CREATE OR REPLACE FUNCTION public.fn_validar_assigned_dev()
            RETURNS trigger
            LANGUAGE plpgsql
            AS $$
            DECLARE
                v_perfil text;
            BEGIN
                SELECT p.nome::text
                  INTO v_perfil
                  FROM public.tb_usuarios u
                  INNER JOIN public.tb_perfis p ON p.id = u.perfil_id
                 WHERE u.id = NEW.usuario_id;

                IF v_perfil IS NULL OR v_perfil <> 'DEV' THEN
                    RAISE EXCEPTION 'Apenas usuários com perfil DEV podem ser atribuídos a testes e execuções.'
                        USING ERRCODE = '23514';
                END IF;

                RETURN NEW;
            END;
            $$;

            DROP TRIGGER IF EXISTS trg_validar_planos_assigned_dev ON public.tb_planos_devs;
            CREATE TRIGGER trg_validar_planos_assigned_dev
                BEFORE INSERT OR UPDATE ON public.tb_planos_devs
                FOR EACH ROW
                EXECUTE FUNCTION public.fn_validar_assigned_dev();

            DROP TRIGGER IF EXISTS trg_validar_execucoes_assigned_dev ON public.tb_execucoes_devs;
            CREATE TRIGGER trg_validar_execucoes_assigned_dev
                BEFORE INSERT OR UPDATE ON public.tb_execucoes_devs
                FOR EACH ROW
                EXECUTE FUNCTION public.fn_validar_assigned_dev();
            """;

        private const string SqlVerificarSchemaPronto = """
            SELECT CASE
                WHEN to_regtype('public.tp_perfil_usuario') IS NOT NULL
                 AND to_regtype('public.tp_status_execucao') IS NOT NULL
                 AND to_regclass('public.tb_perfis') IS NOT NULL
                 AND to_regclass('public.tb_usuarios') IS NOT NULL
                 AND to_regclass('public.tb_projetos') IS NOT NULL
                 AND to_regclass('public.tb_planos_teste') IS NOT NULL
                 AND to_regclass('public.tb_passos_teste') IS NOT NULL
                 AND to_regclass('public.tb_execucoes_teste') IS NOT NULL
                 AND to_regclass('public.tb_empresas') IS NOT NULL
                 AND to_regclass('public.tb_planos_devs') IS NOT NULL
                 AND to_regclass('public.tb_execucoes_devs') IS NOT NULL
                 AND EXISTS (
                     SELECT 1
                     FROM information_schema.columns
                     WHERE table_schema = 'public'
                       AND table_name = 'tb_execucoes_teste'
                       AND column_name = 'executado_por_usuario_id'
                 )
                 AND EXISTS (
                     SELECT 1
                     FROM information_schema.columns
                     WHERE table_schema = 'public'
                       AND table_name = 'tb_usuarios'
                       AND column_name = 'hash_senha'
                       AND data_type = 'bytea'
                 )
                 AND NOT EXISTS (
                     SELECT 1
                     FROM pg_indexes
                     WHERE schemaname = 'public'
                       AND indexname = 'uq_projetos_usuarios_usuario_unico'
                 )
                 AND EXISTS (
                     SELECT 1
                     FROM pg_trigger t
                     INNER JOIN pg_class c ON c.oid = t.tgrelid
                     INNER JOIN pg_namespace n ON n.oid = c.relnamespace
                     WHERE n.nspname = 'public'
                       AND c.relname = 'tb_projetos_usuarios'
                       AND t.tgname = 'trg_validar_vinculo_projeto_usuario'
                       AND NOT t.tgisinternal
                 )
                THEN 1 ELSE 0
            END AS "Value"
            """;

        public Task GarantirSchemaAtualizadoAsync(CancellationToken ct = default) =>
            GarantirSchemaAtualizadoAsync(_context, ct);

        public static async Task GarantirSchemaAtualizadoAsync(
            QaAnalitycsContext context,
            CancellationToken ct = default,
            ILogger? logger = null)
        {
            if (_schemaVerificado) return;

            await _schemaLock.WaitAsync(ct);
            try
            {
                if (_schemaVerificado) return;

                var pronto = await context.Database
                    .SqlQueryRaw<int>(SqlVerificarSchemaPronto)
                    .FirstOrDefaultAsync(ct);

                if (pronto != 1)
                {
                    logger?.LogInformation("Construindo/atualizando schema do banco PostgreSQL automaticamente...");
                    await context.Database.ExecuteSqlRawAsync(BancoSchemaBootstrap.SqlSchemaBaseIdempotente, ct);
                    await context.Database.ExecuteSqlRawAsync(SqlMigracaoIdempotente, ct);
                    await RecarregarTiposNpgsqlAsync(context, ct);
                    logger?.LogInformation("Schema PostgreSQL verificado e pronto para uso.");
                }

                _schemaVerificado = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger?.LogWarning("Schema PostgreSQL ainda indisponível ou em inicialização: {Mensagem}", ex.Message);
            }
            finally
            {
                _schemaLock.Release();
            }
        }

        public static void GarantirSchemaAtualizado(QaAnalitycsContext context, ILogger? logger = null)
        {
            if (_schemaVerificado) return;

            _schemaLock.Wait();
            try
            {
                if (_schemaVerificado) return;

                var pronto = context.Database
                    .SqlQueryRaw<int>(SqlVerificarSchemaPronto)
                    .FirstOrDefault();

                if (pronto != 1)
                {
                    logger?.LogInformation("Construindo/atualizando schema do banco PostgreSQL automaticamente...");
                    context.Database.ExecuteSqlRaw(BancoSchemaBootstrap.SqlSchemaBaseIdempotente);
                    context.Database.ExecuteSqlRaw(SqlMigracaoIdempotente);
                    RecarregarTiposNpgsql(context);
                    logger?.LogInformation("Schema PostgreSQL verificado e pronto para uso.");
                }

                _schemaVerificado = true;
            }
            catch (Exception ex)
            {
                logger?.LogWarning("Schema PostgreSQL ainda indisponível ou em inicialização: {Mensagem}", ex.Message);
            }
            finally
            {
                _schemaLock.Release();
            }
        }

        private static async Task RecarregarTiposNpgsqlAsync(QaAnalitycsContext context, CancellationToken ct)
        {
            NpgsqlConnection.ClearAllPools();
            if (context.Database.GetDbConnection() is NpgsqlConnection npgsqlConn)
            {
                var abriuAqui = npgsqlConn.State != ConnectionState.Open;
                if (abriuAqui) await npgsqlConn.OpenAsync(ct);
                try
                {
                    await npgsqlConn.ReloadTypesAsync(ct);
                }
                finally
                {
                    if (abriuAqui) await npgsqlConn.CloseAsync();
                }
            }
        }

        private static void RecarregarTiposNpgsql(QaAnalitycsContext context)
        {
            NpgsqlConnection.ClearAllPools();
            if (context.Database.GetDbConnection() is NpgsqlConnection npgsqlConn)
            {
                var abriuAqui = npgsqlConn.State != ConnectionState.Open;
                if (abriuAqui) npgsqlConn.Open();
                try
                {
                    npgsqlConn.ReloadTypes();
                }
                finally
                {
                    if (abriuAqui) npgsqlConn.Close();
                }
            }
        }

        public async Task<string?> ObterVideoBase64BackupAsync(int execucaoId, CancellationToken ct = default)
        {
            await GarantirSchemaAtualizadoAsync(ct);

            return await _context.TbMidiasExecucaos
                .AsNoTracking()
                .Where(m => m.ExecucaoTesteId == execucaoId &&
                            m.TipoMidia == TpTipoMidia.VIDEO_WEBM &&
                            !m.EstaExpurgado &&
                            m.ConteudoBase64 != null)
                .OrderByDescending(m => m.Id)
                .Select(m => m.ConteudoBase64)
                .FirstOrDefaultAsync(ct);
        }

        public async Task SalvarVideoBase64BackupAsync(int execucaoId, string videoBase64, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(videoBase64)) return;

            try
            {
                await GarantirSchemaAtualizadoAsync(ct);

                var midiaExistente = await _context.TbMidiasExecucaos
                    .Where(m => m.ExecucaoTesteId == execucaoId &&
                                m.TipoMidia == TpTipoMidia.VIDEO_WEBM &&
                                !m.EstaExpurgado)
                    .OrderByDescending(m => m.Id)
                    .FirstOrDefaultAsync(ct);

                if (midiaExistente != null)
                {
                    midiaExistente.ConteudoBase64 = videoBase64;
                }
                else
                {
                    _context.TbMidiasExecucaos.Add(new TbMidiasExecucao
                    {
                        ExecucaoTesteId = execucaoId,
                        TipoMidia = TpTipoMidia.VIDEO_WEBM,
                        CaminhoArmazenamento = $"/evidencias/{execucaoId}/video.webm",
                        TamanhoBytes = (long)(videoBase64.Length * 0.75),
                        ExpiraEm = DateTime.UtcNow.AddDays(30),
                        EstaExpurgado = false,
                        ConteudoBase64 = videoBase64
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
            EscopoAcessoUsuario? escopo = null,
            CancellationToken ct = default)
        {
            await GarantirSchemaAtualizadoAsync(ct);

            var query = _context.TbExecucoesTestes
                .AsNoTracking()
                .AsSplitQuery()
                .Include(e => e.ExecutadoPorUsuario)
                    .ThenInclude(u => u!.Perfil)
                .Include(e => e.ExecutadoPorUsuario)
                    .ThenInclude(u => u!.TbProjetosUsuarios)
                        .ThenInclude(pu => pu.Projeto)
                            .ThenInclude(pr => pr.EmpresaNavigation)
                .Include(e => e.TbExecucoesDevs)
                    .ThenInclude(ed => ed.Usuario)
                        .ThenInclude(u => u.Perfil)
                .Include(e => e.PlanoTeste)
                    .ThenInclude(p => p!.Projeto)
                .Include(e => e.PlanoTeste)
                    .ThenInclude(p => p!.CriadoPorUsuario)
                        .ThenInclude(u => u!.Perfil)
                .Include(e => e.PlanoTeste)
                    .ThenInclude(p => p!.CriadoPorUsuario)
                        .ThenInclude(u => u!.TbProjetosUsuarios)
                            .ThenInclude(pu => pu.Projeto)
                                .ThenInclude(pr => pr.EmpresaNavigation)
                .Include(e => e.PlanoTeste)
                    .ThenInclude(p => p!.TbPlanosDevs)
                        .ThenInclude(pd => pd.Usuario)
                            .ThenInclude(u => u.Perfil)
                .AsQueryable();

            if (projetoId.HasValue && projetoId.Value > 0)
            {
                query = query.Where(e => e.PlanoTeste != null && e.PlanoTeste.ProjetoId == projetoId.Value);
            }

            query = AplicarEscopoExecucao(query, escopo);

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
                .Select(m => new { m.Id, m.ExecucaoTesteId, m.CaminhoArmazenamento })
                .ToListAsync(ct);

            var midiasVideo = midiasVideoLista
                .GroupBy(m => m.ExecucaoTesteId)
                .ToDictionary(g => g.Key, g => g.First().CaminhoArmazenamento);

            var logsAuditoria = await _context.TbLogsAuditoria
                .AsNoTracking()
                .Include(l => l.Usuario)
                    .ThenInclude(u => u!.Perfil)
                .Include(l => l.Usuario)
                    .ThenInclude(u => u!.TbProjetosUsuarios)
                        .ThenInclude(pu => pu.Projeto)
                            .ThenInclude(pr => pr.EmpresaNavigation)
                .Where(l => l.NomeAcao == AcaoExecucao && recursos.Contains(l.RecursoAfetado))
                .OrderByDescending(l => l.CriadoEm)
                .ToListAsync(ct);

            var autorPorRecurso = logsAuditoria
                .GroupBy(l => l.RecursoAfetado)
                .ToDictionary(g => g.Key, g => g.First().Usuario);

            var avaliacaoPorExecucao = await ObterAvaliacoesDodPorExecucaoAsync(ids, ct);

            var resultado = new List<ExecucaoResumoDto>(execucoes.Count);

            foreach (var e in execucoes)
            {
                autorPorRecurso.TryGetValue(FormatarRecursoExecucao(e.Id), out var usuarioAuditoria);
                var usuarioAutor = e.ExecutadoPorUsuario ?? usuarioAuditoria;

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
                var criadoPorMapeado = e.PlanoTeste?.CriadoPorUsuario != null
                    ? MapearAutor(e.PlanoTeste.CriadoPorUsuario)
                    : autorMapeado;
                var devsAtribuidos = MapearDevsExecucao(e);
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
                    CriadoPor = criadoPorMapeado,
                    ExecutadoPor = autorMapeado,
                    AssignedDevs = devsAtribuidos,
                    AvaliacaoDod = avaliacaoPorExecucao.GetValueOrDefault(e.Id),
                    LiveUrl = $"/api/Playwright/execucoes/{e.Id}/live",
                    VideoUrl = midiasVideo.TryGetValue(e.Id, out var caminhoVideo) ? caminhoVideo : null,
                    RelatorioUrl = $"/api/Playwright/execucoes/{e.Id}/relatorio",
                    ExportarRelatorioUrl = $"/api/Playwright/execucoes/{e.Id}/relatorio/exportar"
                });
            }

            return resultado;
        }

        public async Task<List<HistoricoLogTesteDto>> ListarHistoricoLogsAsync(
            int? projetoId,
            Guid? usuarioId,
            EscopoAcessoUsuario? escopo = null,
            CancellationToken ct = default)
        {
            await GarantirSchemaAtualizadoAsync(ct);

            var query = _context.TbExecucoesTestes
                .AsNoTracking()
                .AsSplitQuery()
                .Include(e => e.ExecutadoPorUsuario)
                    .ThenInclude(u => u!.Perfil)
                .Include(e => e.ExecutadoPorUsuario)
                    .ThenInclude(u => u!.TbProjetosUsuarios)
                        .ThenInclude(pu => pu.Projeto)
                            .ThenInclude(pr => pr.EmpresaNavigation)
                .Include(e => e.TbExecucoesDevs)
                    .ThenInclude(ed => ed.Usuario)
                        .ThenInclude(u => u.Perfil)
                .Include(e => e.PlanoTeste)
                    .ThenInclude(p => p!.Projeto)
                .Include(e => e.PlanoTeste)
                    .ThenInclude(p => p!.CriadoPorUsuario)
                        .ThenInclude(u => u!.Perfil)
                .Include(e => e.PlanoTeste)
                    .ThenInclude(p => p!.CriadoPorUsuario)
                        .ThenInclude(u => u!.TbProjetosUsuarios)
                            .ThenInclude(pu => pu.Projeto)
                                .ThenInclude(pr => pr.EmpresaNavigation)
                .Include(e => e.PlanoTeste)
                    .ThenInclude(p => p!.TbPlanosDevs)
                        .ThenInclude(pd => pd.Usuario)
                            .ThenInclude(u => u.Perfil)
                .Include(e => e.TbPassosExecucaos)
                    .ThenInclude(pe => pe.PassoTeste)
                .AsQueryable();

            if (projetoId.HasValue && projetoId.Value > 0)
            {
                query = query.Where(e => e.PlanoTeste != null && e.PlanoTeste.ProjetoId == projetoId.Value);
            }

            query = AplicarEscopoExecucao(query, escopo);

            var execucoes = await query
                .OrderByDescending(e => e.IniciadoEm)
                .ToListAsync(ct);

            if (execucoes.Count == 0)
            {
                return new List<HistoricoLogTesteDto>();
            }

            var recursos = execucoes.Select(e => FormatarRecursoExecucao(e.Id)).ToList();
            var logsAuditoria = await _context.TbLogsAuditoria
                .AsNoTracking()
                .Include(l => l.Usuario)
                    .ThenInclude(u => u!.Perfil)
                .Include(l => l.Usuario)
                    .ThenInclude(u => u!.TbProjetosUsuarios)
                        .ThenInclude(pu => pu.Projeto)
                            .ThenInclude(pr => pr.EmpresaNavigation)
                .Where(l => l.NomeAcao == AcaoExecucao && recursos.Contains(l.RecursoAfetado))
                .OrderByDescending(l => l.CriadoEm)
                .ToListAsync(ct);

            var autorPorRecurso = logsAuditoria
                .GroupBy(l => l.RecursoAfetado)
                .ToDictionary(g => g.Key, g => g.First().Usuario);

            var execucaoIds = execucoes.Select(e => e.Id).ToList();
            var avaliacaoPorExecucao = await ObterAvaliacoesDodPorExecucaoAsync(execucaoIds, ct);
            var autoresParaAssinatura = execucoes
                .SelectMany(e => new[] { e.ExecutadoPorUsuarioId, e.PlanoTeste?.CriadoPorUsuarioId })
                .Concat(autorPorRecurso.Values.Where(u => u != null).Select(u => (Guid?)u!.Id))
                .Where(id => id.HasValue && id.Value != Guid.Empty)
                .Select(id => id!.Value)
                .Distinct()
                .ToList();
            var assinaturasPadrao = await ObterAssinaturasPadraoUsuariosAsync(autoresParaAssinatura, ct);

            var historico = new List<HistoricoLogTesteDto>(execucoes.Count);

            var cargoUsuarioSolicitante = escopo?.Perfil?.ToString()
                ?? (escopo?.AcessoIrrestrito == false ? string.Empty : "ADMIN");

            foreach (var e in execucoes)
            {
                autorPorRecurso.TryGetValue(FormatarRecursoExecucao(e.Id), out var usuarioAuditoria);
                var usuarioAutor = e.ExecutadoPorUsuario ?? usuarioAuditoria;
                if (usuarioId.HasValue && usuarioAutor?.Id != usuarioId.Value)
                {
                    continue;
                }

                avaliacaoPorExecucao.TryGetValue(e.Id, out var avaliacaoDod);
                string? assinaturaQa = avaliacaoDod?.AssinaturaBase64;
                if (string.IsNullOrWhiteSpace(assinaturaQa) && usuarioAutor != null)
                {
                    assinaturasPadrao.TryGetValue(usuarioAutor.Id, out assinaturaQa);
                }
                if (string.IsNullOrWhiteSpace(assinaturaQa) && e.PlanoTeste?.CriadoPorUsuarioId is { } criadoPorUid)
                {
                    assinaturasPadrao.TryGetValue(criadoPorUid, out assinaturaQa);
                }

                var snapshot = DeserializarSnapshot(e.LogsBrutos);
                var extrasPorNumero = snapshot?.PassosExtras.ToDictionary(p => p.NumeroPasso)
                                      ?? new Dictionary<short, PassoExtraJson>();

                var totalPassos = e.TotalPassos ?? (short)(e.PassosAprovados + e.PassosFalhos + e.PassosAutoCurados + e.PassosIgnorados);
                var statusGeral = MapearStatusGeral(e.StatusExecucao, e.StatusDod);
                var conformidade = totalPassos > 0
                    ? (int)Math.Round(e.PassosAprovados * 100.0 / totalPassos)
                    : 0;
                var duracaoMs = snapshot?.DuracaoTotalMs ?? CalcularDuracaoMs(e.IniciadoEm, e.FinalizadoEm);
                var duracaoSeg = Math.Max(0.0, Math.Round(duracaoMs / 1000.0, 1));
                var (dataStr, horaStr, dataHoraStr) = FormatarDataHoraBrasilia(e.IniciadoEm);

                var autorMapeado = usuarioAutor == null ? null : MapearAutor(usuarioAutor);
                var criadoPorMapeado = e.PlanoTeste?.CriadoPorUsuario != null
                    ? MapearAutor(e.PlanoTeste.CriadoPorUsuario)
                    : autorMapeado;
                var devsAtribuidos = MapearDevsExecucao(e);
                var nomeAutor = !string.IsNullOrWhiteSpace(autorMapeado?.Nome)
                    ? autorMapeado.Nome.Trim()
                    : (!string.IsNullOrWhiteSpace(snapshot?.CommitInfo?.NomeAutor)
                        ? snapshot.CommitInfo.NomeAutor.Trim()
                        : "Execução Automatizada");
                var cargoAutor = autorMapeado?.Cargo?.Trim() ?? string.Empty;
                var emailAutor = autorMapeado?.Email?.Trim() ?? string.Empty;
                var resumoAutor = !string.IsNullOrWhiteSpace(cargoAutor)
                    ? $"{nomeAutor} ({cargoAutor})"
                    : nomeAutor;

                var statusBadge = statusGeral switch
                {
                    "Aprovado" or "AprovadoComRessalvas" => "PASSOU",
                    "Executando" => "EXECUTANDO",
                    "Pendente" => "PENDENTE",
                    _ => "NÃO PASSOU"
                };

                var passosLog = e.TbPassosExecucaos
                    .OrderBy(p => p.NumeroPasso)
                    .Select(pe =>
                    {
                        extrasPorNumero.TryGetValue(pe.NumeroPasso, out var extra);
                        var num = (int)pe.NumeroPasso;
                        var statusPasso = MapearStatusPasso(pe.StatusPasso);
                        var passou = string.Equals(statusPasso, "Aprovado", StringComparison.OrdinalIgnoreCase);
                        var seg = Math.Max(0.1, Math.Round(pe.DuracaoMs / 1000.0, 1));
                        return new HistoricoPassoLogDto
                        {
                            Numero = num,
                            Codigo = pe.PassoTeste?.CodigoIdentificador ?? extra?.Codigo ?? $"TC-{num:D2}",
                            Titulo = pe.PassoTeste?.TituloPasso ?? extra?.Titulo ?? $"Passo {num}",
                            Status = statusPasso,
                            StatusBadge = passou
                                ? "PASSOU"
                                : (string.Equals(statusPasso, "Executando", StringComparison.OrdinalIgnoreCase) ? "EXECUTANDO" : "NÃO PASSOU"),
                            CriterioMinimo = pe.PassoTeste?.EhCriterioCriticoDod ?? extra?.CriterioMinimo ?? true,
                            DuracaoSegundosTexto = $"{seg.ToString("0.0", CultureInfo.InvariantCulture)}s",
                            Erro = pe.DetalhesErro
                        };
                    })
                    .ToList();

                var tituloTeste = e.PlanoTeste?.Titulo ?? snapshot?.Titulo ?? $"Execução E2E #{e.Id}";
                var logsFocados = (snapshot?.Logs ?? new List<string>())
                    .Where(l => !string.IsNullOrWhiteSpace(l) &&
                                !l.Contains("Abrindo navegador Chromium", StringComparison.OrdinalIgnoreCase) &&
                                !l.Contains("Gravação de vídeo", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (logsFocados.Count == 0)
                {
                    logsFocados.Add($"[{horaStr}] Teste '{tituloTeste}' executado por {resumoAutor} ({e.PassosAprovados}/{totalPassos} passos aprovados).");
                }

                historico.Add(new HistoricoLogTesteDto
                {
                    ExecucaoId = e.Id,
                    PlanoTesteId = e.PlanoTesteId,
                    ProjetoId = e.PlanoTeste?.ProjetoId,
                    ProjetoNome = e.PlanoTeste?.Projeto?.Nome,
                    TituloTeste = tituloTeste,
                    UrlAlvo = e.PlanoTeste?.UrlAlvo ?? snapshot?.UrlAlvo ?? string.Empty,
                    FocoTeste = string.IsNullOrWhiteSpace(snapshot?.FocoTeste) ? "Caminho Feliz" : snapshot.FocoTeste,
                    Impacto = string.IsNullOrWhiteSpace(snapshot?.Impacto) ? "Médio" : snapshot.Impacto,
                    StatusTeste = statusGeral,
                    StatusBadge = statusBadge,
                    StatusDod = e.StatusDod.ToString(),
                    TotalPassos = totalPassos,
                    PassosAprovados = e.PassosAprovados,
                    PassosFalhos = e.PassosFalhos,
                    TaxaSucessoPercentual = conformidade,
                    TaxaSucessoTexto = $"{conformidade}% ({e.PassosAprovados}/{totalPassos})",
                    ExecutadoPorId = autorMapeado?.Id,
                    ExecutadoPorNome = nomeAutor,
                    ExecutadoPorCargo = cargoAutor,
                    ExecutadoPorEmail = emailAutor,
                    ExecutadoPorResumo = resumoAutor,
                    CargoUsuarioSolicitante = cargoUsuarioSolicitante,
                    CriadoPor = criadoPorMapeado,
                    AssignedDevs = devsAtribuidos,
                    AvaliacaoDod = avaliacaoDod,
                    AssinaturaQaBase64 = assinaturaQa,
                    IniciadoEm = e.IniciadoEm,
                    FinalizadoEm = e.FinalizadoEm,
                    DataExecucao = dataStr,
                    HoraExecucao = horaStr,
                    DataHoraExecucaoFormatada = dataHoraStr,
                    DuracaoTotalMs = duracaoMs,
                    DuracaoFormatada = $"{duracaoSeg.ToString("0.0", CultureInfo.InvariantCulture)}s",
                    Passos = passosLog,
                    Logs = logsFocados,
                    RelatorioUrl = $"/api/Playwright/execucoes/{e.Id}/relatorio",
                    ExportarRelatorioUrl = $"/api/Playwright/execucoes/{e.Id}/relatorio/exportar"
                });
            }

            return historico;
        }

        public async Task<RelatorioExecucaoMcpDto?> ObterExecucaoDetalhadaAsync(
            int execucaoId,
            CancellationToken ct = default)
        {
            await GarantirSchemaAtualizadoAsync(ct);

            var e = await _context.TbExecucoesTestes
                .AsNoTracking()
                .AsSplitQuery()
                .Include(x => x.ExecutadoPorUsuario)
                    .ThenInclude(u => u!.Perfil)
                .Include(x => x.ExecutadoPorUsuario)
                    .ThenInclude(u => u!.TbProjetosUsuarios)
                        .ThenInclude(pu => pu.Projeto)
                            .ThenInclude(pr => pr.EmpresaNavigation)
                .Include(x => x.TbExecucoesDevs)
                    .ThenInclude(ed => ed.Usuario)
                        .ThenInclude(u => u.Perfil)
                .Include(x => x.PlanoTeste)
                    .ThenInclude(p => p!.Projeto)
                .Include(x => x.PlanoTeste)
                    .ThenInclude(p => p!.CriadoPorUsuario)
                        .ThenInclude(u => u!.Perfil)
                .Include(x => x.PlanoTeste)
                    .ThenInclude(p => p!.CriadoPorUsuario)
                        .ThenInclude(u => u!.TbProjetosUsuarios)
                            .ThenInclude(pu => pu.Projeto)
                                .ThenInclude(pr => pr.EmpresaNavigation)
                .Include(x => x.PlanoTeste)
                    .ThenInclude(p => p!.TbPlanosDevs)
                        .ThenInclude(pd => pd.Usuario)
                            .ThenInclude(u => u.Perfil)
                .Include(x => x.TbPassosExecucaos)
                    .ThenInclude(pe => pe.PassoTeste)
                .Include(x => x.TbAvaliacoesDods)
                    .ThenInclude(a => a.AvaliadoPorUsuario)
                        .ThenInclude(u => u.Perfil)
                .Include(x => x.TbAvaliacoesDods)
                    .ThenInclude(a => a.AvaliadoPorUsuario)
                        .ThenInclude(u => u.TbProjetosUsuarios)
                            .ThenInclude(pu => pu.Projeto)
                                .ThenInclude(pr => pr.EmpresaNavigation)
                .FirstOrDefaultAsync(x => x.Id == execucaoId, ct);

            if (e == null) return null;

            // Consulta leve: busca apenas o caminho do vídeo sem trafegar a coluna conteudo_base64 (evita produto cartesiano de dezenas de MB)
            var videoUrl = await _context.TbMidiasExecucaos
                .AsNoTracking()
                .Where(m => m.ExecucaoTesteId == e.Id &&
                            m.TipoMidia == TpTipoMidia.VIDEO_WEBM &&
                            !m.EstaExpurgado)
                .OrderByDescending(m => m.Id)
                .Select(m => m.CaminhoArmazenamento)
                .FirstOrDefaultAsync(ct);

            var recurso = FormatarRecursoExecucao(e.Id);
            var logAutor = await _context.TbLogsAuditoria
                .AsNoTracking()
                .Include(l => l.Usuario)
                    .ThenInclude(u => u!.Perfil)
                .Include(l => l.Usuario)
                    .ThenInclude(u => u!.TbProjetosUsuarios)
                        .ThenInclude(pu => pu.Projeto)
                            .ThenInclude(pr => pr.EmpresaNavigation)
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
                        ScreenshotDepoisUrl = pe.CaminhoCapturaTela ?? extra?.ScreenshotDepoisUrl ?? extra?.ScreenshotAntesUrl,
                        Acoes = extra?.Acoes ?? new List<RegistroAcaoMcpDto>()
                    };
                })
                .ToList();

            var avaliacao = e.TbAvaliacoesDods
                .OrderByDescending(a => a.AssinadoEm)
                .Select(MapearAvaliacaoDod)
                .FirstOrDefault();

            if (avaliacao != null &&
                string.IsNullOrWhiteSpace(avaliacao.AssinaturaBase64) &&
                avaliacao.AvaliadoPor != null)
            {
                var mapaAss = await ObterAssinaturasPadraoUsuariosAsync(new List<Guid> { avaliacao.AvaliadoPor.Id }, ct);
                if (mapaAss.TryGetValue(avaliacao.AvaliadoPor.Id, out var assPadrao))
                {
                    avaliacao.AssinaturaBase64 = assPadrao;
                }
            }

            var minTotal = passos.Count(p => p.CriterioMinimo);
            var minAprovados = passos.Count(p => p.CriterioMinimo && p.Status == "Aprovado");
            var totalPassos = passos.Count > 0 ? passos.Count : (e.TotalPassos ?? 0);
            var conformidade = totalPassos > 0
                ? (int)Math.Round(e.PassosAprovados * 100.0 / totalPassos)
                : 0;

            var executorEntity = e.ExecutadoPorUsuario ?? logAutor?.Usuario;
            var executadoPorDto = executorEntity == null ? null : MapearAutor(executorEntity);
            var criadoPorDto = e.PlanoTeste?.CriadoPorUsuario != null
                ? MapearAutor(e.PlanoTeste.CriadoPorUsuario)
                : executadoPorDto;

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
                CriadoPor = criadoPorDto,
                ExecutadoPor = executadoPorDto,
                AssignedDevs = MapearDevsExecucao(e),
                AvaliacaoDod = avaliacao,
                Logs = snapshot?.Logs ?? new List<string>(),
                Passos = passos
            };
        }

        public async Task<AvaliacaoDodDto> RegistrarAvaliacaoDodAsync(
            RegistrarAvaliacaoDodDbCommand command,
            CancellationToken ct = default)
        {
            await GarantirSchemaAtualizadoAsync(ct);

            if (!command.TermoAceito)
            {
                throw new DomainException("É obrigatório confirmar que leu e concorda com o conteúdo deste documento para assinar.");
            }

            var execucao = await _context.TbExecucoesTestes
                .AsNoTracking()
                .Include(e => e.PlanoTeste)
                    .ThenInclude(p => p!.Projeto)
                        .ThenInclude(pr => pr!.EmpresaNavigation)
                .FirstOrDefaultAsync(e => e.Id == command.ExecucaoId, ct);

            if (execucao == null)
            {
                throw new KeyNotFoundException($"Execução #{command.ExecucaoId} não encontrada.");
            }

            var avaliador = await _context.TbUsuarios
                .AsNoTracking()
                .Include(u => u.Perfil)
                .Include(u => u.TbProjetosUsuarios)
                    .ThenInclude(pu => pu.Projeto)
                        .ThenInclude(pr => pr.EmpresaNavigation)
                .FirstOrDefaultAsync(u => u.Id == command.UsuarioId, ct)
                ?? throw new KeyNotFoundException($"Usuário com ID {command.UsuarioId} não encontrado.");

            if (avaliador.Perfil.Nome is not (TpPerfilUsuario.QA or TpPerfilUsuario.ADMIN))
            {
                throw new UnauthorizedAccessException("Apenas usuários com perfil QA ou ADMIN podem homologar ou assinar o relatório de DoD.");
            }

            string? assinaturaEfetiva = null;
            if (!string.IsNullOrWhiteSpace(command.AssinaturaBase64) &&
                !command.AssinaturaBase64.Trim().Equals("string", StringComparison.OrdinalIgnoreCase))
            {
                assinaturaEfetiva = NormalizarEValidarAssinaturaBase64(command.AssinaturaBase64);
            }
            else
            {
                var perfilAssinatura = await ObterAssinaturaPerfilAsync(avaliador.Id, ct);
                assinaturaEfetiva = perfilAssinatura?.AssinaturaBase64;
            }

            if (string.IsNullOrWhiteSpace(assinaturaEfetiva))
            {
                throw new DomainException("Desenhe sua assinatura no quadro ou utilize uma assinatura salva antes de assinar o documento.");
            }

            if (command.SalvarAssinatura)
            {
                await SalvarAssinaturaPadraoUsuarioAsync(avaliador.Id, assinaturaEfetiva, ct);
            }

            var cargoStr = avaliador.Perfil.Nome.ToString();
            var empresaProjeto = execucao.PlanoTeste?.Projeto?.EmpresaNavigation?.Nome;
            var empresaIdProjeto = execucao.PlanoTeste?.Projeto?.EmpresaId;
            var autorBase = MapearAutor(avaliador);
            var empresaStr = !string.IsNullOrWhiteSpace(empresaProjeto)
                ? empresaProjeto.Trim()
                : autorBase.Empresa;
            var justificativa = (command.JustificativaTecnica ?? string.Empty).Trim();
            if (justificativa.Equals("string", StringComparison.OrdinalIgnoreCase))
            {
                justificativa = string.Empty;
            }

            if (string.IsNullOrWhiteSpace(justificativa))
            {
                justificativa = $"Documento conferido e assinado digitalmente por {avaliador.Nome} ({cargoStr} - {empresaStr}) com aceite formal dos termos.";
            }
            else if (justificativa.Length < 20)
            {
                throw new DomainException("A justificativa técnica deve ter pelo menos 20 caracteres.");
            }

            var agora = DateTime.UtcNow;
            var hashImagem = string.IsNullOrWhiteSpace(assinaturaEfetiva)
                ? "SEM_IMAGEM"
                : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(assinaturaEfetiva))).ToLowerInvariant();
            var payloadAssinatura = $"{command.ExecucaoId}|{avaliador.Id}|{command.DecisaoParecer}|{agora:O}|{hashImagem}|{justificativa}";
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payloadAssinatura))).ToLowerInvariant();

            var entidade = new TbAvaliacoesDod
            {
                ExecucaoTesteId = command.ExecucaoId,
                AvaliadoPorUsuarioId = avaliador.Id,
                DecisaoParecer = command.DecisaoParecer,
                JustificativaTecnica = justificativa,
                HashAssinatura = hash,
                AssinaturaImagem = assinaturaEfetiva,
                TermoAceito = command.TermoAceito,
                EnderecoIp = command.EnderecoIp,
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
                    cargo = cargoStr,
                    empresa = empresaStr,
                    termoAceito = command.TermoAceito,
                    possuiAssinaturaDesenhada = !string.IsNullOrWhiteSpace(assinaturaEfetiva),
                    hashAssinatura = hash
                }, JsonOpts)
            });

            await _context.SaveChangesAsync(ct);

            var (_, _, dataHoraStr) = FormatarDataHoraBrasilia(entidade.AssinadoEm);
            var autorAvaliacao = MapearAutor(avaliador);
            if (!string.IsNullOrWhiteSpace(empresaProjeto))
            {
                autorAvaliacao.Empresa = empresaProjeto.Trim();
                if (empresaIdProjeto is > 0)
                {
                    autorAvaliacao.EmpresaId = empresaIdProjeto.Value;
                }
            }
            return new AvaliacaoDodDto
            {
                Id = entidade.Id,
                Decisao = entidade.DecisaoParecer.ToString(),
                JustificativaTecnica = entidade.JustificativaTecnica,
                HashAssinatura = entidade.HashAssinatura,
                AssinaturaBase64 = entidade.AssinaturaImagem,
                TermoAceito = entidade.TermoAceito,
                AssinadoEm = entidade.AssinadoEm,
                AssinadoEmFormatado = dataHoraStr,
                AvaliadoPor = autorAvaliacao
            };
        }

        public async Task<List<PlanoListAllDto>> ListarPlanosAsync(
            int? projetoId,
            EscopoAcessoUsuario? escopo = null,
            CancellationToken ct = default)
        {
            await GarantirSchemaAtualizadoAsync(ct);

            var query = _context.TbPlanosTestes
                .AsNoTracking()
                .AsSplitQuery()
                .Include(p => p.Projeto)
                .Include(p => p.CriadoPorUsuario)
                    .ThenInclude(u => u!.Perfil)
                .Include(p => p.CriadoPorUsuario)
                    .ThenInclude(u => u!.TbProjetosUsuarios)
                        .ThenInclude(pu => pu.Projeto)
                            .ThenInclude(pr => pr.EmpresaNavigation)
                .Include(p => p.TbPlanosDevs)
                    .ThenInclude(pd => pd.Usuario)
                        .ThenInclude(u => u.Perfil)
                .Include(p => p.TbPassosTestes)
                .AsQueryable();

            if (projetoId.HasValue && projetoId.Value > 0)
            {
                query = query.Where(p => p.ProjetoId == projetoId.Value);
            }

            query = AplicarEscopoPlano(query, escopo);

            var planos = await query
                .OrderByDescending(p => p.CriadoEm)
                .ToListAsync(ct);

            return planos.Select(MapearPlanoListAll).ToList();
        }

        public async Task<PlanoListAllDto?> ObterPlanoPorIdAsync(int planoId, CancellationToken ct = default)
        {
            await GarantirSchemaAtualizadoAsync(ct);

            var plano = await _context.TbPlanosTestes
                .AsNoTracking()
                .AsSplitQuery()
                .Include(p => p.Projeto)
                .Include(p => p.CriadoPorUsuario)
                    .ThenInclude(u => u!.Perfil)
                .Include(p => p.CriadoPorUsuario)
                    .ThenInclude(u => u!.TbProjetosUsuarios)
                        .ThenInclude(pu => pu.Projeto)
                            .ThenInclude(pr => pr.EmpresaNavigation)
                .Include(p => p.TbPlanosDevs)
                    .ThenInclude(pd => pd.Usuario)
                        .ThenInclude(u => u.Perfil)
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
                CriadoPor = p.CriadoPorUsuario == null ? null : MapearAutor(p.CriadoPorUsuario),
                AssignedDevs = MapearDevsPlano(p),
                TotalPassos = passosOrdenados.Count,
                Passos = passosOrdenados
            };
        }

        private static IQueryable<TbExecucoesTeste> AplicarEscopoExecucao(
            IQueryable<TbExecucoesTeste> query,
            EscopoAcessoUsuario? escopo)
        {
            if (escopo == null || escopo.AcessoIrrestrito)
            {
                return query;
            }

            if (escopo.EhDev)
            {
                if (!escopo.UsuarioId.HasValue)
                {
                    return query.Where(_ => false);
                }

                var uid = escopo.UsuarioId.Value;
                return query.Where(e =>
                    e.TbExecucoesDevs.Any(ed => ed.UsuarioId == uid) ||
                    (!e.TbExecucoesDevs.Any() &&
                     e.PlanoTeste != null &&
                     e.PlanoTeste.TbPlanosDevs.Any(pd => pd.UsuarioId == uid)));
            }

            if (escopo.EhQa)
            {
                if (!escopo.UsuarioId.HasValue)
                {
                    return query.Where(_ => false);
                }

                var uid = escopo.UsuarioId.Value;
                return query.Where(e =>
                    e.ExecutadoPorUsuarioId == uid ||
                    (e.PlanoTeste != null && e.PlanoTeste.CriadoPorUsuarioId == uid));
            }

            if (escopo.ProjetosPermitidos.Count == 0)
            {
                return query.Where(_ => false);
            }

            return query.Where(e => e.PlanoTeste != null && escopo.ProjetosPermitidos.Contains(e.PlanoTeste.ProjetoId));
        }

        private static IQueryable<TbPlanosTeste> AplicarEscopoPlano(
            IQueryable<TbPlanosTeste> query,
            EscopoAcessoUsuario? escopo)
        {
            if (escopo == null || escopo.AcessoIrrestrito)
            {
                return query;
            }

            if (escopo.EhDev)
            {
                if (!escopo.UsuarioId.HasValue)
                {
                    return query.Where(_ => false);
                }

                var uid = escopo.UsuarioId.Value;
                return query.Where(p =>
                    p.TbPlanosDevs.Any(pd => pd.UsuarioId == uid) ||
                    p.TbExecucoesTestes.Any(e => e.TbExecucoesDevs.Any(ed => ed.UsuarioId == uid)));
            }

            if (escopo.EhQa)
            {
                if (!escopo.UsuarioId.HasValue)
                {
                    return query.Where(_ => false);
                }

                var uid = escopo.UsuarioId.Value;
                return query.Where(p =>
                    p.CriadoPorUsuarioId == uid ||
                    p.TbExecucoesTestes.Any(e => e.ExecutadoPorUsuarioId == uid));
            }

            if (escopo.ProjetosPermitidos.Count == 0)
            {
                return query.Where(_ => false);
            }

            return query.Where(p => escopo.ProjetosPermitidos.Contains(p.ProjetoId));
        }

        private static List<DevAtribuidoDto> MapearDevsExecucao(TbExecucoesTeste e)
        {
            if (e.TbExecucoesDevs.Count > 0)
            {
                return MapearDevsAtivos(e.TbExecucoesDevs.Select(ed => ed.Usuario));
            }

            return e.PlanoTeste != null
                ? MapearDevsAtivos(e.PlanoTeste.TbPlanosDevs.Select(pd => pd.Usuario))
                : new List<DevAtribuidoDto>();
        }

        private static List<DevAtribuidoDto> MapearDevsPlano(TbPlanosTeste p)
        {
            return MapearDevsAtivos(p.TbPlanosDevs.Select(pd => pd.Usuario));
        }

        private static List<DevAtribuidoDto> MapearDevsAtivos(IEnumerable<TbUsuario?> usuarios)
        {
            return usuarios
                .Where(u => u != null && u.EstaAtivo)
                .Select(u => u!)
                .GroupBy(u => u.Id)
                .Select(g => MapearDev(g.First()))
                .OrderBy(d => d.Nome)
                .ToList();
        }

        private static DevAtribuidoDto MapearDev(TbUsuario u)
        {
            return new DevAtribuidoDto
            {
                Id = u.Id,
                Nome = u.Nome,
                Email = u.Email,
                Cargo = u.Perfil?.Nome.ToString() ?? "DEV"
            };
        }

        private async Task<Dictionary<int, AvaliacaoDodDto>> ObterAvaliacoesDodPorExecucaoAsync(
            List<int> execucaoIds,
            CancellationToken ct)
        {
            if (execucaoIds.Count == 0)
            {
                return new Dictionary<int, AvaliacaoDodDto>();
            }

            var avaliacoesLista = await _context.TbAvaliacoesDods
                .AsNoTracking()
                .Include(a => a.AvaliadoPorUsuario)
                    .ThenInclude(u => u.Perfil)
                .Include(a => a.AvaliadoPorUsuario)
                    .ThenInclude(u => u.TbProjetosUsuarios)
                        .ThenInclude(pu => pu.Projeto)
                            .ThenInclude(pr => pr.EmpresaNavigation)
                .Where(a => execucaoIds.Contains(a.ExecucaoTesteId))
                .OrderByDescending(a => a.AssinadoEm)
                .ToListAsync(ct);

            return avaliacoesLista
                .GroupBy(a => a.ExecucaoTesteId)
                .ToDictionary(g => g.Key, g => MapearAvaliacaoDod(g.First()));
        }

        private async Task<Dictionary<Guid, string>> ObterAssinaturasPadraoUsuariosAsync(
            List<Guid> usuarioIds,
            CancellationToken ct)
        {
            if (usuarioIds.Count == 0)
            {
                return new Dictionary<Guid, string>();
            }

            try
            {
                var rows = await _context.Database
                    .SqlQueryRaw<UsuarioAssinaturaRow>(
                        "SELECT id AS \"UsuarioId\", assinatura_padrao AS \"AssinaturaBase64\" FROM public.tb_usuarios WHERE id = ANY({0}) AND assinatura_padrao IS NOT NULL",
                        usuarioIds.ToArray())
                    .ToListAsync(ct);

                return rows
                    .Where(r => !string.IsNullOrWhiteSpace(r.AssinaturaBase64))
                    .GroupBy(r => r.UsuarioId)
                    .ToDictionary(g => g.Key, g => g.First().AssinaturaBase64!);
            }
            catch
            {
                return new Dictionary<Guid, string>();
            }
        }

        private sealed class UsuarioAssinaturaRow
        {
            public Guid UsuarioId { get; set; }
            public string? AssinaturaBase64 { get; set; }
        }

        private static AutorExecucaoDto MapearAutor(TbUsuario u)
        {
            var empresaProjeto = u.TbProjetosUsuarios
                .OrderByDescending(pu => pu.AtribuidoEm)
                .Select(pu => pu.Projeto?.EmpresaNavigation)
                .FirstOrDefault();

            return new AutorExecucaoDto
            {
                Id = u.Id,
                Nome = u.Nome,
                Email = u.Email,
                Cargo = u.Perfil?.Nome.ToString() ?? string.Empty,
                EmpresaId = empresaProjeto?.Id ?? 0,
                Empresa = empresaProjeto?.Nome ?? string.Empty
            };
        }

        private static AvaliacaoDodDto MapearAvaliacaoDod(TbAvaliacoesDod a)
        {
            var (_, _, dataHoraStr) = FormatarDataHoraBrasilia(a.AssinadoEm);
            return new AvaliacaoDodDto
            {
                Id = a.Id,
                Decisao = a.DecisaoParecer.ToString(),
                JustificativaTecnica = a.JustificativaTecnica,
                HashAssinatura = a.HashAssinatura,
                AssinaturaBase64 = a.AssinaturaImagem,
                TermoAceito = a.TermoAceito,
                AssinadoEm = a.AssinadoEm,
                AssinadoEmFormatado = dataHoraStr,
                AvaliadoPor = a.AvaliadoPorUsuario == null ? null : MapearAutor(a.AvaliadoPorUsuario)
            };
        }

        private static string NormalizarEValidarAssinaturaBase64(string entrada)
        {
            const int limiteCaracteres = 750_000;
            const int limiteBytesImagem = 512 * 1024;
            var limpo = entrada.Trim();
            if (limpo.Equals("string", StringComparison.OrdinalIgnoreCase))
            {
                throw new DomainException("Envie a imagem da assinatura desenhada em Base64 (PNG).");
            }
            if (limpo.Length > limiteCaracteres)
            {
                throw new DomainException("A imagem da assinatura excede o tamanho máximo permitido (500 KB).");
            }

            var mime = "image/png";
            var base64Puro = limpo;

            if (limpo.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                var idxVirgula = limpo.IndexOf(',');
                if (idxVirgula <= 5 || idxVirgula >= limpo.Length - 1)
                {
                    throw new DomainException("Data URI da assinatura inválido.");
                }

                var cabecalho = limpo[5..idxVirgula].ToLowerInvariant();
                if (!cabecalho.StartsWith("image/png") &&
                    !cabecalho.StartsWith("image/webp") &&
                    !cabecalho.StartsWith("image/jpeg"))
                {
                    throw new DomainException("Formato de assinatura não suportado. Utilize PNG, WEBP ou JPEG.");
                }

                mime = cabecalho.Split(';')[0];
                base64Puro = limpo[(idxVirgula + 1)..].Trim();
            }

            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(base64Puro);
            }
            catch (FormatException)
            {
                throw new DomainException("O conteúdo da assinatura não é um Base64 válido.");
            }

            if (bytes.Length < 16)
            {
                throw new DomainException("A imagem da assinatura enviada está vazia ou incompleta.");
            }

            if (bytes.Length > limiteBytesImagem)
            {
                throw new DomainException("A imagem da assinatura excede o tamanho máximo permitido (500 KB).");
            }

            bool ehPng = bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47;
            bool ehJpeg = bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;
            bool ehWebp = bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
                          bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50;

            if (ehPng) mime = "image/png";
            else if (ehJpeg) mime = "image/jpeg";
            else if (ehWebp) mime = "image/webp";

            return $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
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
            => BrasiliaTimeHelper.FormatarDataHoraCurta(dataUtc);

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
