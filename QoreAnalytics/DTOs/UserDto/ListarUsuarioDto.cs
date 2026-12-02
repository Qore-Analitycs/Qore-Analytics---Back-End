using System;
using System.Collections.Generic;

namespace QoreAnalytics.DTOs.UserDto
{
    public class ListarUsuarioDto
    {
        public Guid Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public bool Ativo { get; set; }
        public CargoDto Cargo { get; set; } = new();
        public string? Imagem { get; set; }
        public int? ProjetoId { get; set; }
        public string? Projeto { get; set; }
        public List<ProjetoResumoUsuarioDto> Projetos { get; set; } = new();
    }

    public class ProjetoResumoUsuarioDto
    {
        public int Id { get; set; }
        public string Nome { get; set; } = string.Empty;
    }

    public class CargoDto
    {
        public int Id { get; set; }
        public string Nome { get; set; } = string.Empty;
    }
}
