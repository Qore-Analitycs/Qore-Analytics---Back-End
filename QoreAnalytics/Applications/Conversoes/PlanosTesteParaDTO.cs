using QoreAnalytics.DTOs.PlanosTesteDto;
using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Models;


namespace QoreAnalytics.Applications.Conversoes
{
    public static class PlanosTesteParaDTO
    {
        public static LerPlanosTesteDto ConverterParaDto(TbPlanosTeste planosTeste)
        {
            return new LerPlanosTesteDto
            {
                Id = planosTeste.Id,
                CriadoEm = planosTeste.CriadoEm,
                TituloTeste = planosTeste.Titulo,
                UrlAlvo = planosTeste.UrlAlvo,
                ModeloIaUtilizado = planosTeste.ModeloIaUtilizado,
                PromptOrigem = planosTeste.PromptOrigem,
                ProjetoId = planosTeste.ProjetoId
            };
        }
    }
}
