using QoreAnalytics.Enums;
using System.ComponentModel.DataAnnotations;

namespace QoreAnalytics.DTOs.UserDto
{
    public class CriarUsuarioDto
    {
        public string Nome { get; set; }
        public string Email { get; set; }
        public string Senha { get; set; }
        public short PerfilId { get; set; }

        [EnumDataType(typeof(TpEmpresa))]
        public TpEmpresa? Empresa { get; set; }
    }
}
