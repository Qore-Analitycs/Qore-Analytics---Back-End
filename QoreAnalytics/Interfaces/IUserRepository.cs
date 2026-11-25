using QoreAnalytics.DTOs.PaginadoDto.UsuarioPaginadoDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Models;
using QoreAnalytics.Repositories;

namespace QoreAnalytics.Interfaces
{
    public interface IUserRepository
    {
        UsuarioPaginadoDto ObterUsuarios(int pagina, int tamanhoPagina, string? nome, int? cargo, bool? status, TpEmpresa? empresa);
        List<ContagemPorCargoDto> ContarPorCargo();
        TbUsuario? ObterUsuarioPorId(Guid id);
        TbUsuario? ObterUsuarioPorEmail(string email);
        void DesativarUsuario(Guid id);
        void AlterarUsuario(TbUsuario usuario);
        void AlterarFoto(Guid usuarioId, string caminho);
        void AtivarUsuario(Guid id);
        void CriarUsuario(TbUsuario usuario);
        
    }
}
