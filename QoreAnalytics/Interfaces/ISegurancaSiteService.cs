using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace QoreAnalytics.Interfaces
{
    /// <summary>
    /// Valida se URLs, prompts ou páginas carregadas contêm conteúdo malicioso, sensível ou pornográfico antes e durante a automação.
    /// </summary>
    public interface ISegurancaSiteService
    {
        Task ValidarSiteAntesDeAcessarAsync(
            string? urlAlvo,
            string? contextoOuPrompt = null,
            IEnumerable<string>? urlsAdicionais = null,
            CancellationToken ct = default);

        Task ValidarPaginaCarregadaAsync(
            string? urlAtual,
            string? tituloPagina,
            string? snapshotDom,
            CancellationToken ct = default);

        void ValidarSiteAntesDeAcessarSync(
            string? urlAlvo,
            string? contextoOuPrompt = null,
            IEnumerable<string>? urlsAdicionais = null);

        void ValidarUrlCadastroProjeto(string? urlAlvo);
    }
}
