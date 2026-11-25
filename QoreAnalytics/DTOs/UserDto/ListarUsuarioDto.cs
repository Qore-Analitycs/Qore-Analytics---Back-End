using QoreAnalytics.Enums;

namespace QoreAnalytics.DTOs.UserDto
{
    public class ListarUsuarioDto
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public string Email { get; set; }
        public bool Ativo { get; set; }
        public CargoDto Cargo { get; set; }
        public string Imagem { get; set; } = string.Empty;
        public int EmpresaId { get; set; }
        public string Empresa { get; set; } = string.Empty;
    }

    public class CargoDto
    {
        public int Id { get; set; }
        public string Nome { get; set; }
    }
}
