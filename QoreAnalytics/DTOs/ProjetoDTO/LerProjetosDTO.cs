using System;
using System.Collections.Generic;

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

        public string UrlAlvo { get; set; } = string.Empty;

        public int TotalPlanos { get; set; }

        public int TotalExecucoes { get; set; }

        public int TotalTestesExecutados { get; set; }

        public string DetalheMonitoramento { get; set; } = string.Empty;

        public double SaudePercentual { get; set; } = 100.0;

        public string BadgeStatus { get; set; } = "Operacional";

        public string NivelSaude { get; set; } = "azul";

        public long LatenciaMediaMs { get; set; }

        public string LatenciaTexto { get; set; } = "0ms";

        public int AlertasAbertos { get; set; }

        public string MetricaSecundaria { get; set; } = "latência: 0ms";

        public DateTime? UltimaExecucaoEm { get; set; }

        public List<UsuarioResumoDTO> Usuarios { get; set; } = new();
    }

    public class UsuarioResumoDTO
    {
        public Guid Id { get; set; }

        public string Nome { get; set; } = null!;

        public string Email { get; set; } = null!;

        public string Cargo { get; set; } = string.Empty;

        public bool Ativo { get; set; }
    }
}
