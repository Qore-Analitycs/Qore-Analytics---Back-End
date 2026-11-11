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
        public PlanosTesteService(IPlanosTesteRepository planosTesteRepository)
        {
            _planosTesteRepository = planosTesteRepository;
        }


        public LerPlanosTesteDto ObterPorId(int id)
        {
            TbPlanosTeste? projeto = _planosTesteRepository.ObterPorId(id);
            if (projeto == null)
            {
                throw new KeyNotFoundException($"Projeto com ID {id} não foi encontrado.");
            }

            return PlanosTesteParaDTO.ConverterParaDto(projeto);
        }

        public List<LerPlanosTesteDto> Listar()
        {
            List<TbPlanosTeste> listaBanco = _planosTesteRepository.Listar();
            return listaBanco.Select(PlanosTesteParaDTO.ConverterParaDto).ToList();
        }
        public void Remover(int id)
        {
            TbPlanosTeste? planosTesteBanco = _planosTesteRepository.ObterPorId(id);
            if (planosTesteBanco == null)
            {
                throw new KeyNotFoundException($"Projeto com ID {id} não foi encontrado.");
            }
            _planosTesteRepository.Remover(planosTesteBanco);
        }

        public LerPlanosTesteDto Adicionar(CriarPlanosTesteDto criarPlanosTesteDto)
        {
            ValidarDadosPlanoTeste(criarPlanosTesteDto.TituloTeste,
                                    criarPlanosTesteDto.UrlAlvo,
                                    criarPlanosTesteDto.ProjetoId,
                                    criarPlanosTesteDto.ModeloIaUtilizado,
                                    criarPlanosTesteDto.PromptOrigem);
            ValidarUrl(criarPlanosTesteDto.UrlAlvo);

            TbPlanosTeste novoPLanoTestes = new TbPlanosTeste
            {
                Titulo = criarPlanosTesteDto.TituloTeste,
                UrlAlvo = criarPlanosTesteDto.UrlAlvo,
                ModeloIaUtilizado = criarPlanosTesteDto.ModeloIaUtilizado,
                CriadoEm = DateTime.UtcNow,
                PromptOrigem = criarPlanosTesteDto.PromptOrigem,
                ProjetoId = criarPlanosTesteDto.ProjetoId,

            };
            _planosTesteRepository.Adicionar(novoPLanoTestes);
            return PlanosTesteParaDTO.ConverterParaDto(novoPLanoTestes);
        }
        public LerPlanosTesteDto Atualizar(int id, AtuaizarPlanosTesteDto dto)
        {
            TbPlanosTeste? planoBanco = _planosTesteRepository.ObterPorId(id);
            if (planoBanco == null)
            {
                throw new KeyNotFoundException($"Plano de teste com ID {id} não foi encontrado.");
            }

            planoBanco.Titulo = dto.Titulo;
            planoBanco.UrlAlvo = dto.UrlAlvo;
            planoBanco.ModeloIaUtilizado = dto.ModeloIaUtilizado;
            planoBanco.PromptOrigem = dto.PromptOrigem;
            planoBanco.ProjetoId = dto.ProjetoId;

            _planosTesteRepository.Atualizar(planoBanco);

            return PlanosTesteParaDTO.ConverterParaDto(planoBanco);
        }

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
