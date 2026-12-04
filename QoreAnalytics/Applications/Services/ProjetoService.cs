using System;
using System.Collections.Generic;
using System.Linq;
using QoreAnalytics.Applications.Conversoes;
using QoreAnalytics.DTOs.PaginadoDto;
using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;

namespace QoreAnalytics.Applications.Services
{
    public class ProjetoService
    {
        private readonly IProjetoRepository _projetoRepository;
        private readonly IEmpresaRepository _empresaRepository;
        private readonly ExecucaoAoVivoStore? _liveStore;
        private readonly IAppCacheService? _cache;
        private readonly ISegurancaSiteService? _segurancaSite;

        public ProjetoService(
            IProjetoRepository projetoRepository,
            IEmpresaRepository empresaRepository,
            ExecucaoAoVivoStore? liveStore = null,
            IAppCacheService? cache = null,
            ISegurancaSiteService? segurancaSite = null)
        {
            _projetoRepository = projetoRepository;
            _empresaRepository = empresaRepository;
            _liveStore = liveStore;
            _cache = cache;
            _segurancaSite = segurancaSite;
        }

        public PaginadoDto<LerProjetosDTO> Listar(
            string? nome = null,
            string? empresa = null,
            int? empresaId = null,
            bool? status = null,
            int? pagina = null,
            int? tamanhoPagina = null,
            IReadOnlyList<int>? projetosPermitidos = null)
        {
            int paginaAtual = Math.Max(pagina ?? 1, 1);
            int tamanho = Math.Clamp(tamanhoPagina ?? 10, 1, 100);

            if (_cache == null || TemExecucaoAoVivoParaFiltro(projetosPermitidos))
            {
                return CarregarProjetosPaginados(nome, empresa, empresaId, status, paginaAtual, tamanho, projetosPermitidos);
            }

            var key = CacheKeyBuilder.Build(
                "list",
                nome,
                empresa,
                empresaId > 0 ? empresaId : null,
                status,
                paginaAtual,
                tamanho,
                FormatarPermitidos(projetosPermitidos));

            return _cache.GetOrCreate(
                CacheNamespaces.Projetos,
                key,
                () => CarregarProjetosPaginados(nome, empresa, empresaId, status, paginaAtual, tamanho, projetosPermitidos));
        }

        private PaginadoDto<LerProjetosDTO> CarregarProjetosPaginados(
            string? nome,
            string? empresa,
            int? empresaId,
            bool? status,
            int paginaAtual,
            int tamanho,
            IReadOnlyList<int>? projetosPermitidos)
        {
            // resolve o filtro de empresa para um id (o filtro roda no banco)
            int? empresaFiltroId = empresaId > 0 ? empresaId : null;

            if (empresaFiltroId == null && !string.IsNullOrWhiteSpace(empresa))
            {
                var empFiltro = _empresaRepository.ObterPorReferencia(empresa);
                empresaFiltroId = empFiltro?.Id ?? -1; // -1: empresa não existe, não casa com nenhum projeto
            }

            var (listaBanco, total) = _projetoRepository.Listar(
                nome,
                empresaFiltroId,
                status,
                paginaAtual,
                tamanho,
                projetosPermitidos);

            // metadados e telemetria só dos itens da página
            var metadados = _projetoRepository.ObterMetadadosProjetos(listaBanco);
            var telemetrias = _projetoRepository.ObterTelemetriaProjetos(listaBanco);
            var empresasPorId = _empresaRepository.Listar().ToDictionary(e => e.Id);

            var itens = listaBanco.Select(p =>
            {
                var (empId, empNomeMeta, ativo) = metadados.TryGetValue(p.Id, out var m)
                    ? m
                    : ((int)Enums.TpEmpresa.ALFA_SOLUCOES, null, true);

                var empNome = empresasPorId.TryGetValue(empId, out var empReg)
                    ? empReg.Nome
                    : empNomeMeta;

                telemetrias.TryGetValue(p.Id, out var telemetria);
                telemetria = EnriquecerTelemetriaComLive(p.Id, telemetria);

                return ProjetoParaDTO.ConverterParaDto(p, empId, empNome, ativo, telemetria);
            }).ToList();

            return new PaginadoDto<LerProjetosDTO>
            {
                TotalItens = total,
                Itens = itens
            };
        }
        public LerProjetosDTO ObterPorId(int id)
        {
            if (_cache == null || TemExecucaoAoVivoParaProjeto(id))
            {
                TbProjeto projeto = ObterProjetoOuFalhar(id);
                return ConverterProjetoComEmpresa(projeto);
            }

            return _cache.GetOrCreate(
                CacheNamespaces.Projetos,
                CacheKeyBuilder.Build("by-id", id),
                () =>
                {
                    TbProjeto projeto = ObterProjetoOuFalhar(id);
                    return ConverterProjetoComEmpresa(projeto);
                });
        }

        public LerProjetosDTO Adicionar(CriarProjetoDTO dto)
        {
            ValidarNome(dto.Nome, null);
            List<TbUsuario> usuariosVinculados = ValidarEObterUsuarios(dto.UsuariosIds, null);
            EmpresaRegistro empresa = ResolverEmpresaObrigatoria(dto.Empresa, dto.EmpresaId);

            var urlAlvoLimpa = !string.IsNullOrWhiteSpace(dto.UrlAlvo) &&
                               !dto.UrlAlvo.Trim().Equals("string", StringComparison.OrdinalIgnoreCase) &&
                               !dto.UrlAlvo.Trim().Equals("null", StringComparison.OrdinalIgnoreCase)
                ? dto.UrlAlvo.Trim()
                : string.Empty;

            if (!string.IsNullOrWhiteSpace(urlAlvoLimpa))
            {
                ValidarUrlAlvoProjeto(urlAlvoLimpa);
            }

            TbProjeto novoProjeto = new TbProjeto
            {
                Nome = dto.Nome.Trim(),
                CriadoEm = DateTime.UtcNow,
                UrlAlvo = urlAlvoLimpa,
                UrlSwagger = null,
                EmpresaId = empresa.Id,
                Ativo = true,
                Usuarios = usuariosVinculados
            };

            _projetoRepository.Adicionar(novoProjeto);
            InvalidarCachesProjeto();

            return ProjetoParaDTO.ConverterParaDto(novoProjeto, empresa.Id, empresa.Nome, ativo: true);
        }

        public LerProjetosDTO Atualizar(int id, AtualizarProjetoDTO dto)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            ValidarNome(dto.Nome, id);

            var metaAtual = _projetoRepository.ObterMetadadosProjeto(projetoBanco);

            if (dto.UsuariosIds != null)
            {
                List<TbUsuario> usuariosVinculados = ValidarEObterUsuarios(dto.UsuariosIds, id);
                projetoBanco.Usuarios.Clear();
                foreach (var usuario in usuariosVinculados)
                {
                    projetoBanco.Usuarios.Add(usuario);
                }
            }

            EmpresaRegistro? empresaInformada = ResolverEmpresaOpcional(dto.Empresa, dto.EmpresaId);
            int novaEmpresaId = empresaInformada?.Id ?? metaAtual.EmpresaId;
            string novaEmpresaNome = empresaInformada?.Nome
                ?? _empresaRepository.ObterPorId(metaAtual.EmpresaId)?.Nome
                ?? metaAtual.EmpresaNome
                ?? Enums.TpEmpresa.ALFA_SOLUCOES.NomeExibicao();
            bool novoAtivo = dto.Ativo ?? metaAtual.Ativo;

            projetoBanco.Nome = dto.Nome.Trim();
            if (dto.UrlAlvo != null && string.IsNullOrWhiteSpace(dto.UrlAlvo))
            {
                projetoBanco.UrlAlvo = string.Empty;
            }
            else if (!string.IsNullOrWhiteSpace(dto.UrlAlvo) &&
                     !dto.UrlAlvo.Trim().Equals("string", StringComparison.OrdinalIgnoreCase) &&
                     !dto.UrlAlvo.Trim().Equals("null", StringComparison.OrdinalIgnoreCase))
            {
                var novaUrl = dto.UrlAlvo.Trim();
                ValidarUrlAlvoProjeto(novaUrl);
                projetoBanco.UrlAlvo = novaUrl;
            }
            else
            {
                projetoBanco.UrlAlvo ??= string.Empty;
            }
            projetoBanco.EmpresaId = novaEmpresaId;
            projetoBanco.Ativo = novoAtivo;

            _projetoRepository.Atualizar(projetoBanco);
            InvalidarCachesProjeto();

            return ProjetoParaDTO.ConverterParaDto(projetoBanco, novaEmpresaId, novaEmpresaNome, novoAtivo);
        }

        public LerProjetosDTO AlterarStatus(int id, bool ativo)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            var meta = _projetoRepository.ObterMetadadosProjeto(projetoBanco);
            var empNome = _empresaRepository.ObterPorId(meta.EmpresaId)?.Nome
                ?? meta.EmpresaNome
                ?? Enums.TpEmpresa.ALFA_SOLUCOES.NomeExibicao();

            _projetoRepository.SalvarMetadadosProjeto(projetoBanco.Id, meta.EmpresaId, empNome, ativo);
            InvalidarCachesProjeto();
            return ProjetoParaDTO.ConverterParaDto(projetoBanco, meta.EmpresaId, empNome, ativo);
        }

        public LerProjetosDTO DefinirUsuarios(int id, List<Guid>? usuariosIds)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            List<TbUsuario> usuariosVinculados = ValidarEObterUsuarios(usuariosIds, id);

            projetoBanco.Usuarios.Clear();
            foreach (var usuario in usuariosVinculados)
            {
                projetoBanco.Usuarios.Add(usuario);
            }

            _projetoRepository.Atualizar(projetoBanco);
            InvalidarCachesProjeto();
            return ConverterProjetoComEmpresa(projetoBanco);
        }

        public LerProjetosDTO AdicionarUsuario(int id, Guid usuarioId)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            var usuario = ValidarEObterUsuarios(new List<Guid> { usuarioId }, id).First();

            if (!projetoBanco.Usuarios.Any(u => u.Id == usuario.Id))
            {
                projetoBanco.Usuarios.Add(usuario);
                _projetoRepository.Atualizar(projetoBanco);
                InvalidarCachesProjeto();
            }

            return ConverterProjetoComEmpresa(projetoBanco);
        }

        public LerProjetosDTO RemoverUsuario(int id, Guid usuarioId)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            var existente = projetoBanco.Usuarios.FirstOrDefault(u => u.Id == usuarioId);

            if (existente != null)
            {
                projetoBanco.Usuarios.Remove(existente);
                _projetoRepository.Atualizar(projetoBanco);
                InvalidarCachesProjeto();
            }

            return ConverterProjetoComEmpresa(projetoBanco);
        }

        public void Remover(int id)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            _projetoRepository.Remover(projetoBanco);
            InvalidarCachesProjeto();
        }

        private TbProjeto ObterProjetoOuFalhar(int id)
        {
            return _projetoRepository.ObterPorId(id)
                ?? throw new KeyNotFoundException($"Projeto com ID {id} não foi encontrado.");
        }

        private LerProjetosDTO ConverterProjetoComEmpresa(TbProjeto projeto)
        {
            var meta = _projetoRepository.ObterMetadadosProjeto(projeto);
            var nomeEmpresa = _empresaRepository.ObterPorId(meta.EmpresaId)?.Nome ?? meta.EmpresaNome;
            var telemetrias = _projetoRepository.ObterTelemetriaProjetos(new[] { projeto });
            telemetrias.TryGetValue(projeto.Id, out var telemetria);
            telemetria = EnriquecerTelemetriaComLive(projeto.Id, telemetria);
            return ProjetoParaDTO.ConverterParaDto(projeto, meta.EmpresaId, nomeEmpresa, meta.Ativo, telemetria);
        }

        private ProjetoTelemetriaRegistro? EnriquecerTelemetriaComLive(
            int projetoId,
            ProjetoTelemetriaRegistro? telemetria)
        {
            if (_liveStore == null) return telemetria;

            var emExecucao = _liveStore.ListarSnapshots().Any(s =>
                s.ProjetoId == projetoId &&
                (string.Equals(s.StatusGeral, "Executando", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(s.StatusGeral, "Pendente", StringComparison.OrdinalIgnoreCase)));

            if (!emExecucao) return telemetria;

            telemetria ??= new ProjetoTelemetriaRegistro { ProjetoId = projetoId };
            telemetria.EmExecucao = true;
            telemetria.BadgeStatus = "Operacional";
            telemetria.NivelSaude = "azul";
            return telemetria;
        }

        private bool TemExecucaoAoVivoParaProjeto(int projetoId) =>
            _liveStore != null && _liveStore.ListarSnapshots().Any(s =>
                s.ProjetoId == projetoId &&
                (string.Equals(s.StatusGeral, "Executando", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(s.StatusGeral, "Pendente", StringComparison.OrdinalIgnoreCase)));

        private bool TemExecucaoAoVivoParaFiltro(IReadOnlyList<int>? projetosPermitidos)
        {
            if (_liveStore == null) return false;
            var permitidosSet = projetosPermitidos?.ToHashSet();

            return _liveStore.ListarSnapshots().Any(s =>
                (string.Equals(s.StatusGeral, "Executando", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(s.StatusGeral, "Pendente", StringComparison.OrdinalIgnoreCase)) &&
                (permitidosSet == null || (s.ProjetoId.HasValue && permitidosSet.Contains(s.ProjetoId.Value))));
        }

        private static string FormatarPermitidos(IReadOnlyList<int>? projetosPermitidos)
        {
            if (projetosPermitidos == null) return "all";
            if (projetosPermitidos.Count == 0) return "none";
            return string.Join(",", projetosPermitidos.Distinct().OrderBy(x => x));
        }

        private void InvalidarCachesProjeto() =>
            _cache?.InvalidateNamespace(
                CacheNamespaces.Projetos,
                CacheNamespaces.Empresas,
                CacheNamespaces.Dashboard,
                CacheNamespaces.Usuarios,
                CacheNamespaces.Planos,
                CacheNamespaces.Execucoes,
                CacheNamespaces.Historico,
                CacheNamespaces.Relatorios);

        private void ValidarNome(string nome, int? idProjetoAtual)
        {
            if (string.IsNullOrWhiteSpace(nome) || nome.Trim().Length < 2 || nome.Trim().Length > 150)
            {
                throw new DomainException("O nome do projeto deve ter entre 2 e 150 caracteres.");
            }

            if (_projetoRepository.NomeExiste(nome, idProjetoAtual))
            {
                throw new DomainException($"Já existe um projeto cadastrado com o nome '{nome.Trim()}'.");
            }
        }

        private void ValidarUrlAlvoProjeto(string url)
        {
            if (url.Length > 300)
            {
                throw new DomainException("A URL alvo do projeto deve ter no máximo 300 caracteres.");
            }

            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new DomainException("Informe uma URL alvo válida (http:// ou https://).");
            }

            _segurancaSite?.ValidarUrlCadastroProjeto(url);
        }

        private EmpresaRegistro ResolverEmpresaObrigatoria(string? empresa, int? empresaId)
        {
            var resolvida = ResolverEmpresaOpcional(empresa, empresaId);
            if (resolvida != null)
                return resolvida;

            throw new DomainException("Todo projeto deve estar atribuído a uma empresa válida. Informe 'empresaId' ou 'empresa'.");
        }

        private EmpresaRegistro? ResolverEmpresaOpcional(string? empresa, int? empresaId)
        {
            EmpresaRegistro? porId = null;
            if (empresaId.HasValue && empresaId.Value > 0)
            {
                porId = _empresaRepository.ObterPorId(empresaId.Value)
                    ?? throw new DomainException($"Empresa com ID {empresaId.Value} não foi encontrada.");
            }

            var empresaTexto = string.IsNullOrWhiteSpace(empresa) ||
                               empresa.Trim().Equals("string", StringComparison.OrdinalIgnoreCase) ||
                               empresa.Trim().Equals("null", StringComparison.OrdinalIgnoreCase)
                ? null
                : empresa.Trim();

            EmpresaRegistro? porTexto = null;
            if (empresaTexto != null)
            {
                porTexto = _empresaRepository.ObterPorReferencia(empresaTexto)
                    ?? throw new DomainException($"Empresa '{empresaTexto}' não foi encontrada.");
            }

            if (porId != null && porTexto != null && porId.Id != porTexto.Id)
            {
                throw new DomainException($"Os campos 'empresaId' ({porId.Id}) e 'empresa' ('{porTexto.Nome}') apontam para empresas diferentes.");
            }

            return porId ?? porTexto;
        }

        private List<TbUsuario> ValidarEObterUsuarios(List<Guid>? usuariosIds, int? projetoIdAtual = null)
        {
            if (usuariosIds == null || usuariosIds.Count == 0)
            {
                return new List<TbUsuario>();
            }

            var idsDistintos = usuariosIds.Distinct().ToList();
            var usuariosEncontrados = _projetoRepository.ObterUsuariosPorIds(idsDistintos);

            if (usuariosEncontrados.Count != idsDistintos.Count)
            {
                var idsNaoEncontrados = idsDistintos.Except(usuariosEncontrados.Select(u => u.Id));
                throw new DomainException($"Os seguintes usuários não foram encontrados ou estão inativos: {string.Join(", ", idsNaoEncontrados)}");
            }

            return usuariosEncontrados;
        }
    }
}
