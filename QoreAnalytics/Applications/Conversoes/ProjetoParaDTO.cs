using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Enums;
using QoreAnalytics.Models;

namespace QoreAnalytics.Applications.Conversoes
{
    public static class ProjetoParaDTO
    {
        public static LerProjetosDTO ConverterParaDto(
            TbProjeto projeto,
            int empresaId = 1,
            string? empresaNome = null,
            bool ativo = true)
        {
            var nomeEmpresaResolvido = !string.IsNullOrWhiteSpace(empresaNome)
                ? empresaNome.Trim()
                : (Enum.IsDefined(typeof(TpEmpresa), empresaId)
                    ? ((TpEmpresa)empresaId).NomeExibicao()
                    : TpEmpresa.ALFA_SOLUCOES.NomeExibicao());

            return new LerProjetosDTO
            {
                Id = projeto.Id,
                CriadoEm = projeto.CriadoEm,
                Nome = projeto.Nome,
                EmpresaId = empresaId,
                Empresa = nomeEmpresaResolvido,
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
