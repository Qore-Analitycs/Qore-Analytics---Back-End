using System;
using System.Collections.Generic;
using QoreAnalytics.DTOs.PaginadoDto;
using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Models;

namespace QoreAnalytics.Interfaces
{
    public sealed class ProjetoTelemetriaRegistro
    {
        public int ProjetoId { get; set; }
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
        public bool EmExecucao { get; set; }
    }

    public interface IProjetoRepository
    {
        (List<TbProjeto> Itens, int Total) Listar(
            string? nome,
            int? empresaId,
            bool? status,
            int pagina,
            int tamanhoPagina,
            IReadOnlyList<int>? projetosPermitidos = null);
        TbProjeto? ObterPorId(int id);
        bool NomeExiste(string nome, int? idIgnorar = null);
        void Adicionar(TbProjeto projeto);
        void Atualizar(TbProjeto projeto);
        void Remover(TbProjeto projeto);
        List<TbUsuario> ObterUsuariosPorIds(List<Guid> ids);
        List<TbProjetosUsuario> ObterVinculosDeUsuarios(List<Guid> usuariosIds);
        Dictionary<int, (int EmpresaId, string? EmpresaNome, bool Ativo)> ObterMetadadosProjetos(IEnumerable<TbProjeto> projetos);
        (int EmpresaId, string? EmpresaNome, bool Ativo) ObterMetadadosProjeto(TbProjeto projeto);
        void SalvarMetadadosProjeto(int projetoId, int empresaId, string empresaNome, bool ativo);
        Dictionary<int, ProjetoTelemetriaRegistro> ObterTelemetriaProjetos(IEnumerable<TbProjeto> projetos);
    }
}
