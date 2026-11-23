using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Models;

namespace QoreAnalytics.Applications.Conversoes
{
    public static class ProjetoParaDTO
    {
        public static LerProjetosDTO ConverterParaDto(TbProjeto projeto)
        {
            return new LerProjetosDTO
            {
                Id = projeto.Id,
                CriadoEm = projeto.CriadoEm,
                Nome = projeto.Nome,
                UrlAlvo = projeto.UrlAlvo,
                UrlSwagger = projeto.UrlSwagger,
                Usuarios = projeto.Usuarios.Select(u => new UsuarioResumoDTO
                {
                    Id = u.Id,
                    Nome = u.Nome,
                    Email = u.Email,
                    Cargo = u.Perfil?.Nome.ToString() ?? string.Empty
                }).ToList()
            };
        }
    }
}
