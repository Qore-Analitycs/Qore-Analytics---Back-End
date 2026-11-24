using QoreAnalytics.DTOs.UserDto;

namespace QoreAnalytics.DTOs.PaginadoDto.UsuarioPaginadoDto
{
    public class UsuarioPaginadoDto : PaginadoDto<ListarUsuarioDto>
    {
        public List<ContagemPorCargoDto> PorCargo { get; set; } = new();
    }

    public class ContagemPorCargoDto
    {
        public int CargoId { get; set; }
        public string Nome { get; set; } = string.Empty;
        public int Quantidade { get; set; }
    }
}
