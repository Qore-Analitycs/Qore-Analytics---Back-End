using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
using QoreAnalytics.Enums;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using QoreAnalytics.Repositories;

namespace QoreAnalytics.Applications.Services
{
    public class ProjetoAcessoService : IProjetoAcessoService
    {
        private readonly QaAnalitycsContext _context;

        public ProjetoAcessoService(QaAnalitycsContext context)
        {
            _context = context;
        }

        public Guid? ResolverUsuarioEfetivoId(ClaimsPrincipal? user, Guid? usuarioIdFallback = null)
        {
            var claimId = user?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (Guid.TryParse(claimId, out var jwtUsuarioId) && jwtUsuarioId != Guid.Empty)
            {
                // Quando há JWT autenticado, a identidade do token prevalece sobre query string.
                return jwtUsuarioId;
            }

            return usuarioIdFallback.HasValue && usuarioIdFallback.Value != Guid.Empty
                ? usuarioIdFallback.Value
                : null;
        }

        public async Task<EscopoAcessoUsuario> ResolverEscopoAsync(
            ClaimsPrincipal? user,
            Guid? usuarioIdFallback = null,
            CancellationToken ct = default)
        {
            var efetivoId = ResolverUsuarioEfetivoId(user, usuarioIdFallback);
            if (!efetivoId.HasValue)
            {
                return CriarEscopoAnonimo();
            }

            await ExecucaoRepositorio.GarantirSchemaAtualizadoAsync(_context, ct);

            var usuario = await _context.TbUsuarios
                .AsNoTracking()
                .Include(u => u.Perfil)
                .Include(u => u.TbProjetosUsuarios)
                .FirstOrDefaultAsync(u => u.Id == efetivoId.Value && u.EstaAtivo, ct);

            return MapearEscopo(usuario);
        }

        public EscopoAcessoUsuario ResolverEscopo(
            ClaimsPrincipal? user,
            Guid? usuarioIdFallback = null)
        {
            var efetivoId = ResolverUsuarioEfetivoId(user, usuarioIdFallback);
            if (!efetivoId.HasValue)
            {
                return CriarEscopoAnonimo();
            }

            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            var usuario = _context.TbUsuarios
                .AsNoTracking()
                .Include(u => u.Perfil)
                .Include(u => u.TbProjetosUsuarios)
                .FirstOrDefault(u => u.Id == efetivoId.Value && u.EstaAtivo);

            return MapearEscopo(usuario);
        }

        public async Task<FiltroProjetosResolvido> ResolverFiltroAsync(
            ClaimsPrincipal? user,
            int? projetoIdSolicitado,
            Guid? usuarioIdFallback = null,
            CancellationToken ct = default)
        {
            var escopo = await ResolverEscopoAsync(user, usuarioIdFallback, ct);
            return ConstruirFiltro(escopo, projetoIdSolicitado);
        }

        public FiltroProjetosResolvido ResolverFiltro(
            ClaimsPrincipal? user,
            int? projetoIdSolicitado,
            Guid? usuarioIdFallback = null)
        {
            var escopo = ResolverEscopo(user, usuarioIdFallback);
            return ConstruirFiltro(escopo, projetoIdSolicitado);
        }

        public void GarantirAcessoProjeto(EscopoAcessoUsuario escopo, int? projetoId)
        {
            if (escopo.AcessoIrrestrito)
            {
                return;
            }

            if (!projetoId.HasValue || !escopo.ProjetosPermitidos.Contains(projetoId.Value))
            {
                throw new UnauthorizedAccessException(
                    $"Acesso negado: usuários {escopo.Perfil} só podem visualizar dados dos projetos aos quais estão atribuídos.");
            }
        }

        private static EscopoAcessoUsuario CriarEscopoAnonimo() => new()
        {
            UsuarioId = null,
            Perfil = null,
            ProjetosPermitidos = Array.Empty<int>()
        };

        private static EscopoAcessoUsuario MapearEscopo(TbUsuario? usuario)
        {
            if (usuario == null)
            {
                throw new UnauthorizedAccessException("Usuário não encontrado ou inativo para o escopo de acesso informado.");
            }

            var perfil = usuario.Perfil.Nome;
            if (perfil == TpPerfilUsuario.ADMIN)
            {
                return new EscopoAcessoUsuario
                {
                    UsuarioId = usuario.Id,
                    Perfil = TpPerfilUsuario.ADMIN,
                    ProjetosPermitidos = Array.Empty<int>()
                };
            }

            var projetos = usuario.TbProjetosUsuarios
                .OrderByDescending(pu => pu.AtribuidoEm)
                .ThenBy(pu => pu.ProjetoId)
                .Select(pu => pu.ProjetoId)
                .Distinct()
                .ToList();

            // DEV possui vínculo único; QA pode possuir múltiplos projetos.
            if (perfil == TpPerfilUsuario.DEV && projetos.Count > 1)
            {
                projetos = new List<int> { projetos[0] };
            }

            return new EscopoAcessoUsuario
            {
                UsuarioId = usuario.Id,
                Perfil = perfil,
                ProjetosPermitidos = projetos
            };
        }

        private static FiltroProjetosResolvido ConstruirFiltro(EscopoAcessoUsuario escopo, int? projetoIdSolicitado)
        {
            var projetoFiltro = projetoIdSolicitado is > 0 ? projetoIdSolicitado : null;

            if (projetoFiltro.HasValue && !escopo.AcessoIrrestrito && !escopo.ProjetosPermitidos.Contains(projetoFiltro.Value))
            {
                throw new UnauthorizedAccessException(
                    $"Acesso negado ao projeto #{projetoFiltro.Value}. Usuários {escopo.Perfil} só podem visualizar projetos aos quais estão atribuídos.");
            }

            IReadOnlyList<int>? projetosPermitidos = projetoFiltro.HasValue
                ? new[] { projetoFiltro.Value }
                : (escopo.AcessoIrrestrito ? null : escopo.ProjetosPermitidos);

            return new FiltroProjetosResolvido
            {
                Escopo = escopo,
                ProjetoIdSolicitado = projetoFiltro,
                ProjetosPermitidos = projetosPermitidos
            };
        }
    }
}
