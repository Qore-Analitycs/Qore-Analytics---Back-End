using System;
using System.Linq;
using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Enums;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;

namespace QoreAnalytics.Applications.Conversoes
{
    public static class ProjetoParaDTO
    {
        public static LerProjetosDTO ConverterParaDto(
            TbProjeto projeto,
            int empresaId = 1,
            string? empresaNome = null,
            bool ativo = true,
            ProjetoTelemetriaRegistro? telemetria = null)
        {
            var nomeEmpresaResolvido = !string.IsNullOrWhiteSpace(empresaNome)
                ? empresaNome.Trim()
                : (Enum.IsDefined(typeof(TpEmpresa), empresaId)
                    ? ((TpEmpresa)empresaId).NomeExibicao()
                    : TpEmpresa.ALFA_SOLUCOES.NomeExibicao());

            var urlAlvo = !string.IsNullOrWhiteSpace(telemetria?.UrlAlvo)
                ? telemetria.UrlAlvo
                : (projeto.UrlAlvo ?? string.Empty);

            return new LerProjetosDTO
            {
                Id = projeto.Id,
                CriadoEm = projeto.CriadoEm,
                Nome = projeto.Nome,
                EmpresaId = empresaId,
                Empresa = nomeEmpresaResolvido,
                Ativo = ativo,
                UrlAlvo = urlAlvo,
                TotalPlanos = telemetria?.TotalPlanos ?? 0,
                TotalExecucoes = telemetria?.TotalExecucoes ?? 0,
                TotalTestesExecutados = telemetria?.TotalTestesExecutados ?? 0,
                DetalheMonitoramento = telemetria?.DetalheMonitoramento ?? "0 planos • 0 repositório(s)",
                SaudePercentual = telemetria?.SaudePercentual ?? 100.0,
                BadgeStatus = telemetria?.BadgeStatus ?? "Operacional",
                NivelSaude = telemetria?.NivelSaude ?? "azul",
                LatenciaMediaMs = telemetria?.LatenciaMediaMs ?? 0,
                LatenciaTexto = telemetria?.LatenciaTexto ?? "0ms",
                AlertasAbertos = telemetria?.AlertasAbertos ?? 0,
                MetricaSecundaria = telemetria?.MetricaSecundaria ?? "latência: 0ms",
                UltimaExecucaoEm = telemetria?.UltimaExecucaoEm,
                Usuarios = projeto.Usuarios.Select(u => new UsuarioResumoDTO
                {
                    Id = u.Id,
                    Nome = u.Nome,
                    Email = u.Email,
                    Cargo = u.Perfil?.Nome.ToString() ?? string.Empty,
                    Ativo = u.EstaAtivo
                }).ToList()
            };
        }
    }
}
