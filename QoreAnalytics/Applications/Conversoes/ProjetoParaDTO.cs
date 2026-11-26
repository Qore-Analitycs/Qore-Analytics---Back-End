using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Enums;
using QoreAnalytics.Models;

namespace QoreAnalytics.Applications.Conversoes
{
    public static class ProjetoParaDTO
    {
        public static LerProjetosDTO ConverterParaDto(
            TbProjeto projeto,
            TpEmpresa empresa = TpEmpresa.ALFA_SOLUCOES,
            bool ativo = true)
        {
            return new LerProjetosDTO
            {
                Id = projeto.Id,
                CriadoEm = projeto.CriadoEm,
                Nome = projeto.Nome,
                EmpresaId = (int)empresa,
                Empresa = empresa.NomeExibicao(),
                Ativo = ativo,
                Usuarios = projeto.Usuarios.Select(u => new UsuarioResumoDTO
                {
                    Id = u.Id,
                    Nome = u.Nome,
                    Email = u.Email,
                    Cargo = u.Perfil?.Nome.ToString() ?? string.Empty,
                    EmpresaId = (int)u.Empresa,
                    Empresa = u.Empresa.NomeExibicao(),
                    Ativo = u.EstaAtivo
                }).ToList()
            };
        }
    }
}
