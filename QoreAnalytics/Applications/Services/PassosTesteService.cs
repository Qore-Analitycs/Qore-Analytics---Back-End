using QoreAnalytics.Applications.Conversoes;
using QoreAnalytics.DTOs.PassosTesteDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Regras de negócio e orquestração CRUD para os passos de um plano de teste.
    /// </summary>
    public class PassosTesteService
    {
        private readonly IPassosTesteRepository _passosTesteRepository;

        public PassosTesteService(IPassosTesteRepository passosTesteRepository)
        {
            _passosTesteRepository = passosTesteRepository;
        }

        public List<LerPassosTesteDto> Listar()
        {
            List<TbPassosTeste> passos = _passosTesteRepository.Listar();
            return passos.Select(PassosTesteParaDTO.ConverterParaDto).ToList();
        }

        public List<LerPassosTesteDto> ListarPorPlanoId(int planoTesteId)
        {
            if (planoTesteId <= 0)
            {
                throw new DomainException("Informe um ID de plano de teste válido.");
            }

            if (_passosTesteRepository.ObterPlanoPorId(planoTesteId) == null)
            {
                throw new KeyNotFoundException($"Plano de teste com ID {planoTesteId} não foi encontrado.");
            }

            List<TbPassosTeste> passos = _passosTesteRepository.ListarPorPlanoId(planoTesteId);
            return passos.Select(PassosTesteParaDTO.ConverterParaDto).ToList();
        }

        public LerPassosTesteDto ObterPorId(int id)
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
        }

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
    }
}
