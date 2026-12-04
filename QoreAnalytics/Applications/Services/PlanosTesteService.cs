using QoreAnalytics.Applications.Conversoes;
using QoreAnalytics.DTOs.PlanosTesteDto;
using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using QoreAnalytics.Repositories;

namespace QoreAnalytics.Applications.Services
{
    public class PlanosTesteService
    {
        private readonly IPlanosTesteRepository _planosTesteRepository;
        private readonly IAppCacheService? _cache;
        private readonly ISegurancaSiteService? _segurancaSite;

        public PlanosTesteService(
            IPlanosTesteRepository planosTesteRepository,
            IAppCacheService? cache = null,
            ISegurancaSiteService? segurancaSite = null)
        {
            _planosTesteRepository = planosTesteRepository;
            _cache = cache;
            _segurancaSite = segurancaSite;
        }


        public LerPlanosTesteDto ObterPorId(int id)
        {
            if (_cache == null)
            {
                return CarregarPorId(id);
            }

            return _cache.GetOrCreate(
                CacheNamespaces.Planos,
                CacheKeyBuilder.Build("crud-id", id),
                () => CarregarPorId(id));
        }

        public List<LerPlanosTesteDto> Listar()
        {
            if (_cache == null)
            {
                return CarregarTodos();
            }

            return _cache.GetOrCreate(
                CacheNamespaces.Planos,
                "crud-all",
                CarregarTodos);
        }

        private LerPlanosTesteDto CarregarPorId(int id)
        {
            TbPlanosTeste? plano = _planosTesteRepository.ObterPorId(id);
            if (plano == null)
            {
                throw new KeyNotFoundException($"Plano de teste com ID {id} não foi encontrado.");
            }

            return PlanosTesteParaDTO.ConverterParaDto(plano);
        }

        private List<LerPlanosTesteDto> CarregarTodos()
        {
            List<TbPlanosTeste> listaBanco = _planosTesteRepository.Listar();
            return listaBanco.Select(PlanosTesteParaDTO.ConverterParaDto).ToList();
        }
        public void Remover(int id)
        {
            TbPlanosTeste? planosTesteBanco = _planosTesteRepository.ObterPorId(id);
            if (planosTesteBanco == null)
            {
                throw new KeyNotFoundException($"Plano de teste com ID {id} não foi encontrado.");
            }
            _planosTesteRepository.Remover(planosTesteBanco);
            InvalidarCachesPlanos();
        }

        public LerPlanosTesteDto Adicionar(CriarPlanosTesteDto criarPlanosTesteDto)
        {
            ValidarDadosPlanoTeste(criarPlanosTesteDto.TituloTeste,
                                    criarPlanosTesteDto.UrlAlvo,
                                    criarPlanosTesteDto.ProjetoId,
                                    criarPlanosTesteDto.ModeloIaUtilizado,
                                    criarPlanosTesteDto.PromptOrigem);

            TbPlanosTeste novoPLanoTestes = new TbPlanosTeste
            {
                Titulo = criarPlanosTesteDto.TituloTeste.Trim(),
                UrlAlvo = criarPlanosTesteDto.UrlAlvo.Trim(),
                ModeloIaUtilizado = criarPlanosTesteDto.ModeloIaUtilizado,
                CriadoEm = DateTime.UtcNow,
                PromptOrigem = criarPlanosTesteDto.PromptOrigem,
                ProjetoId = criarPlanosTesteDto.ProjetoId,

            };
            _planosTesteRepository.Adicionar(novoPLanoTestes);
            InvalidarCachesPlanos();
            return PlanosTesteParaDTO.ConverterParaDto(novoPLanoTestes);
        }
        public LerPlanosTesteDto Atualizar(int id, AtuaizarPlanosTesteDto dto)
        {
            TbPlanosTeste? planoBanco = _planosTesteRepository.ObterPorId(id);
            if (planoBanco == null)
            {
                throw new KeyNotFoundException($"Plano de teste com ID {id} não foi encontrado.");
            }

            ValidarDadosPlanoTeste(dto.Titulo,
                                    dto.UrlAlvo,
                                    dto.ProjetoId,
                                    dto.ModeloIaUtilizado,
                                    dto.PromptOrigem);

            planoBanco.Titulo = dto.Titulo.Trim();
            planoBanco.UrlAlvo = dto.UrlAlvo.Trim();
            planoBanco.ModeloIaUtilizado = dto.ModeloIaUtilizado;
            planoBanco.PromptOrigem = dto.PromptOrigem;
            planoBanco.ProjetoId = dto.ProjetoId;

            _planosTesteRepository.Atualizar(planoBanco);
            InvalidarCachesPlanos();

            return PlanosTesteParaDTO.ConverterParaDto(planoBanco);
        }

        private void InvalidarCachesPlanos() =>
            _cache?.InvalidateNamespace(
                CacheNamespaces.Planos,
                CacheNamespaces.Dashboard,
                CacheNamespaces.Execucoes,
                CacheNamespaces.Historico);

        private void ValidarDadosPlanoTeste(
            string titulo,
            string urlAlvo,
            int projetoId,
            string? modeloIaUtilizado,
            string? promptOrigem)
        {
            if (projetoId <= 0)
            {
                throw new DomainException("É obrigatório vincular o plano de teste a um projeto válido.");
            }

            if (_planosTesteRepository.ObterProjetoPorId(projetoId) == null)
            {
                throw new KeyNotFoundException($"Projeto com ID {projetoId} não foi encontrado.");
            }
            if (string.IsNullOrWhiteSpace(titulo) || titulo.Trim().Length < 3 || titulo.Trim().Length > 150)
            {
                throw new DomainException("O título do plano de teste deve conter entre 3 e 150 caracteres.");
            }

            if (string.IsNullOrWhiteSpace(urlAlvo))
            {
                throw new DomainException("A URL alvo do teste é obrigatória.");
            }

            if (!ValidarUrl(urlAlvo))
            {
                throw new DomainException("A URL alvo informada não é válida. Exemplo: https://meuapp.com");
            }

            if (urlAlvo.Trim().Length > 300)
            {
                throw new DomainException("A URL alvo não pode exceder 300 caracteres.");
            }

            _segurancaSite?.ValidarSiteAntesDeAcessarSync(urlAlvo, promptOrigem);

            if (!string.IsNullOrWhiteSpace(modeloIaUtilizado) && modeloIaUtilizado.Trim().Length > 100)
            {
                throw new DomainException("O nome do modelo de IA não pode exceder 100 caracteres.");
            }

            if (!string.IsNullOrWhiteSpace(promptOrigem) && promptOrigem.Trim().Length > 4000)
            {
                throw new DomainException("O prompt de origem não pode exceder 4000 caracteres.");
            }
        }
        private static bool ValidarUrl(string url)
        {
            return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uriResult)
                   && (uriResult.Scheme == Uri.UriSchemeHttp || uriResult.Scheme == Uri.UriSchemeHttps);
        }

      

    }
}
