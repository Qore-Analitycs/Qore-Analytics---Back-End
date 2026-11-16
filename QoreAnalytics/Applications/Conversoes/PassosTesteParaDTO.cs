using QoreAnalytics.DTOs.PassosTesteDto;
using QoreAnalytics.Models;

namespace QoreAnalytics.Applications.Conversoes
{
    public static class PassosTesteParaDTO
    {
        public static LerPassosTesteDto ConverterParaDto(TbPassosTeste passoTeste)
        {
            return new LerPassosTesteDto
            {
                Id = passoTeste.Id,
                PlanoTesteId = passoTeste.PlanoTesteId,
                NumeroPasso = passoTeste.NumeroPasso,
                TipoTeste = passoTeste.TipoTeste,
                TituloPasso = passoTeste.TituloPasso,
                AcaoExecucao = passoTeste.AcaoExecucao,
                ResultadoEsperado = passoTeste.ResultadoEsperado,
                EhCriterioCriticoDod = passoTeste.EhCriterioCriticoDod,
                EhSeletorEstrito = passoTeste.EhSeletorEstrito,
                CodigoIdentificador = passoTeste.CodigoIdentificador
            };
        }
    }
}
