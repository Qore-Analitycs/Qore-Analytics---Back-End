using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using QoreAnalytics.DTOs.PlaywrightDto;
using QoreAnalytics.Enums;

namespace QoreAnalytics.Interfaces
{
    public sealed class EscopoAcessoUsuario
    {
        public Guid? UsuarioId { get; init; }
        public TpPerfilUsuario? Perfil { get; init; }
        public bool EhDev => Perfil == TpPerfilUsuario.DEV;
        public bool EhQa => Perfil == TpPerfilUsuario.QA;
        public bool EhAdmin => Perfil == TpPerfilUsuario.ADMIN;

        /// <summary>
        /// True apenas para ADMIN (acesso global irrestrito);
        /// False para chamadas anônimas, DEV (somente leitura dos testes atribuídos) e QA (testes gerados/executados por ele nos projetos vinculados).
        /// </summary>
        public bool AcessoIrrestrito => Perfil == TpPerfilUsuario.ADMIN;

        public IReadOnlyList<int> ProjetosPermitidos { get; init; } = Array.Empty<int>();

        public bool PodeAcessarProjeto(int? projetoId) =>
            AcessoIrrestrito || (projetoId.HasValue && ProjetosPermitidos.Contains(projetoId.Value));

        public bool PodeAcessarExecucao(
            Guid? criadoPorUsuarioId,
            Guid? executadoPorUsuarioId,
            IEnumerable<Guid>? assignedDevs)
        {
            if (AcessoIrrestrito)
            {
                return true;
            }

            if (EhDev)
            {
                return UsuarioId.HasValue &&
                       assignedDevs != null &&
                       assignedDevs.Contains(UsuarioId.Value);
            }

            if (EhQa)
            {
                return UsuarioId.HasValue &&
                       (executadoPorUsuarioId == UsuarioId.Value || criadoPorUsuarioId == UsuarioId.Value);
            }

            return false;
        }
    }

    public sealed class FiltroProjetosResolvido
    {
        public required EscopoAcessoUsuario Escopo { get; init; }
        public int? ProjetoIdSolicitado { get; init; }

        /// <summary>
        /// Null indica ADMIN / acesso irrestrito; lista vazia indica DEV/QA sem projetos vinculados em tb_projetos_usuarios.
        /// </summary>
        public IReadOnlyList<int>? ProjetosPermitidos { get; init; }

        public bool SemAcesso => ProjetosPermitidos is { Count: 0 };
    }

    public interface IProjetoAcessoService
    {
        Guid? ResolverUsuarioEfetivoId(ClaimsPrincipal? user, Guid? usuarioIdFallback = null);

        Task<EscopoAcessoUsuario> ResolverEscopoAsync(
            ClaimsPrincipal? user,
            Guid? usuarioIdFallback = null,
            CancellationToken ct = default);

        EscopoAcessoUsuario ResolverEscopo(
            ClaimsPrincipal? user,
            Guid? usuarioIdFallback = null);

        Task<FiltroProjetosResolvido> ResolverFiltroAsync(
            ClaimsPrincipal? user,
            int? projetoIdSolicitado,
            Guid? usuarioIdFallback = null,
            CancellationToken ct = default);

        FiltroProjetosResolvido ResolverFiltro(
            ClaimsPrincipal? user,
            int? projetoIdSolicitado,
            Guid? usuarioIdFallback = null);

        void GarantirAcessoProjeto(EscopoAcessoUsuario escopo, int? projetoId);

        void GarantirPermissaoCriacaoExecucaoTeste(EscopoAcessoUsuario escopo);

        void GarantirAcessoExecucao(
            EscopoAcessoUsuario escopo,
            Guid? criadoPorUsuarioId,
            Guid? executadoPorUsuarioId,
            IEnumerable<Guid>? assignedDevs);

        Task<List<DevAtribuidoDto>> ValidarDevsAtribuidosAsync(
            IEnumerable<Guid>? devIds,
            bool obrigatorio,
            int? projetoId = null,
            CancellationToken ct = default);
    }
}
