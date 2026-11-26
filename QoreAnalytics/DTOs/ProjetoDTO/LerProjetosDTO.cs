namespace QoreAnalytics.DTOs.ProjetoDTO
{
    public class LerProjetosDTO
    {
        public int Id { get; set; }

        public DateTime CriadoEm { get; set; }

        public string Nome { get; set; } = null!;

        public int EmpresaId { get; set; }

        public string Empresa { get; set; } = string.Empty;

        public bool Ativo { get; set; } = true;

        public string Status => Ativo ? "Ativo" : "Inativo";

        public int TotalUsuarios => Usuarios?.Count ?? 0;

        public List<UsuarioResumoDTO> Usuarios { get; set; } = new();
    }

    public class UsuarioResumoDTO
    {
        public Guid Id { get; set; }

        public string Nome { get; set; } = null!;

        public string Email { get; set; } = null!;

        public string Cargo { get; set; } = string.Empty;

        public int EmpresaId { get; set; }

        public string Empresa { get; set; } = string.Empty;

        public bool Ativo { get; set; }
    }
}
