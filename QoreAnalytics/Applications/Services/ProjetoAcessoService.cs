using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
using QoreAnalytics.DTOs.PlaywrightDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using QoreAnalytics.Repositories;

namespace QoreAnalytics.Applications.Services
{
    public class ProjetoAcessoService : IProjetoAcessoService
    {
        public const string HttpContextEscopoKey = "Qore.EscopoAcessoUsuario";

        private readonly QaAnalitycsContext _context;
        private readonly IHttpContextAccessor? _httpContextAccessor;

        public ProjetoAcessoService(
            QaAnalitycsContext context,
            IHttpContextAccessor? httpContextAccessor = null)
        {
            _context = context;
            _httpContextAccessor = httpContextAccessor;
        }

        public Guid? ResolverUsuarioEfetivoId(ClaimsPrincipal? user, Guid? usuarioIdFallback = null)
        {
            var claimId = user?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (Guid.TryParse(claimId, out var jwtUsuarioId) && jwtUsuarioId != Guid.Empty)
            {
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

            if (_httpContextAccessor?.HttpContext?.Items.TryGetValue(HttpContextEscopoKey, out var cached) == true &&
                cached is EscopoAcessoUsuario escopoReq &&
                escopoReq.UsuarioId == efetivoId.Value)
            {
                return escopoReq;
            }

            await ExecucaoRepositorio.GarantirSchemaAtualizadoAsync(_context, ct);

            var usuario = await _context.TbUsuarios
                .AsNoTracking()
                .Include(u => u.Perfil)
                .Include(u => u.TbProjetosUsuarios)
                .FirstOrDefaultAsync(u => u.Id == efetivoId.Value && u.EstaAtivo, ct);

            var escopo = MapearEscopo(usuario);
            if (_httpContextAccessor?.HttpContext != null)
            {
                _httpContextAccessor.HttpContext.Items[HttpContextEscopoKey] = escopo;
            }
            return escopo;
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

            if (_httpContextAccessor?.HttpContext?.Items.TryGetValue(HttpContextEscopoKey, out var cached) == true &&
                cached is EscopoAcessoUsuario escopoReq &&
                escopoReq.UsuarioId == efetivoId.Value)
            {
                return escopoReq;
            }

            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            var usuario = _context.TbUsuarios
                .AsNoTracking()
                .Include(u => u.Perfil)
                .Include(u => u.TbProjetosUsuarios)
                .FirstOrDefault(u => u.Id == efetivoId.Value && u.EstaAtivo);

            var escopo = MapearEscopo(usuario);
            if (_httpContextAccessor?.HttpContext != null)
            {
                _httpContextAccessor.HttpContext.Items[HttpContextEscopoKey] = escopo;
            }
            return escopo;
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
                    $"Acesso negado: usuários {escopo.Perfil} só podem visualizar projetos aos quais estão atribuídos.");
            }
        }

        public void GarantirPermissaoCriacaoExecucaoTeste(EscopoAcessoUsuario escopo)
        {
            if (escopo.EhDev)
            {
                throw new UnauthorizedAccessException(
                    "Acesso negado: usuários com perfil DEV possuem acesso somente leitura e não podem criar ou executar testes.");
            }
        }

        public void GarantirAcessoExecucao(
            EscopoAcessoUsuario escopo,
            Guid? criadoPorUsuarioId,
            Guid? executadoPorUsuarioId,
            IEnumerable<Guid>? assignedDevs)
        {
            if (escopo.AcessoIrrestrito)
            {
                return;
            }

            if (!escopo.PodeAcessarExecucao(criadoPorUsuarioId, executadoPorUsuarioId, assignedDevs))
            {
                var motivo = escopo.EhDev
                    ? "Acesso negado: usuário DEV só pode visualizar execuções em que seu ID esteja atribuído em assignedDevs."
                    : "Acesso negado: usuário QA só pode visualizar execuções e planos gerados/executados por ele.";

                throw new UnauthorizedAccessException(motivo);
            }
        }

        public async Task<List<DevAtribuidoDto>> ValidarDevsAtribuidosAsync(
            IEnumerable<Guid>? devIds,
            bool obrigatorio,
            int? projetoId = null,
            CancellationToken ct = default)
        {
            var ids = (devIds ?? Array.Empty<Guid>())
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();

            if (ids.Count == 0)
            {
                if (projetoId is > 0)
                {
                    await ExecucaoRepositorio.GarantirSchemaAtualizadoAsync(_context, ct);

                    var devsProjeto = await _context.TbUsuarios
                        .AsNoTracking()
                        .Include(u => u.Perfil)
                        .Where(u => u.EstaAtivo &&
                                    u.Perfil.Nome == TpPerfilUsuario.DEV &&
                                    u.TbProjetosUsuarios.Any(pu => pu.ProjetoId == projetoId.Value))
                        .ToListAsync(ct);

                    if (devsProjeto.Count > 0)
                    {
                        return MapearDevsDto(devsProjeto);
                    }
                }

                if (obrigatorio)
                {
                    throw new DomainException("Ao criar ou executar um teste como QA, é obrigatório atrelar ao menos um usuário com cargo DEV em 'assignedDevs'.");
                }

                return new List<DevAtribuidoDto>();
            }

            await ExecucaoRepositorio.GarantirSchemaAtualizadoAsync(_context, ct);

            var usuarios = await _context.TbUsuarios
                .AsNoTracking()
                .Include(u => u.Perfil)
                .Include(u => u.TbProjetosUsuarios)
                .Where(u => ids.Contains(u.Id) && u.EstaAtivo)
                .ToListAsync(ct);

            if (usuarios.Count != ids.Count)
            {
                var naoEncontrados = ids.Except(usuarios.Select(u => u.Id));
                throw new DomainException($"Usuário(s) em 'assignedDevs' não encontrado(s) ou inativo(s): {string.Join(", ", naoEncontrados)}.");
            }

            var naoDevs = usuarios.Where(u => u.Perfil?.Nome != TpPerfilUsuario.DEV).ToList();
            if (naoDevs.Count > 0)
            {
                throw new DomainException(
                    $"Apenas usuários com cargo DEV podem ser atribuídos em 'assignedDevs'. Inválido(s): {string.Join(", ", naoDevs.Select(u => $"{u.Nome} ({u.Perfil?.Nome})"))}.");
            }

            if (projetoId is > 0)
            {
                var foraDoProjeto = usuarios
                    .Where(u => !u.TbProjetosUsuarios.Any(pu => pu.ProjetoId == projetoId.Value))
                    .ToList();

                if (foraDoProjeto.Count > 0)
                {
                    throw new DomainException(
                        $"O(s) usuário(s) DEV não está(ão) vinculado(s) ao projeto #{projetoId.Value}: {string.Join(", ", foraDoProjeto.Select(u => u.Nome))}.");
                }
            }

            return MapearDevsDto(usuarios);
        }

        private static List<DevAtribuidoDto> MapearDevsDto(IEnumerable<TbUsuario> usuarios) =>
            usuarios
                .OrderBy(u => u.Nome)
                .Select(u => new DevAtribuidoDto
                {
                    Id = u.Id,
                    Nome = u.Nome,
                    Email = u.Email,
                    Cargo = TpPerfilUsuario.DEV.ToString()
                })
                .ToList();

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

            return new EscopoAcessoUsuario
            {
                UsuarioId = usuario.Id,
                Perfil = perfil,
                ProjetosPermitidos = projetos
            };
        }

        private FiltroProjetosResolvido ConstruirFiltro(EscopoAcessoUsuario escopo, int? projetoIdSolicitado)
        {
            var projetoFiltro = projetoIdSolicitado is > 0 ? projetoIdSolicitado : null;

            if (projetoFiltro.HasValue && !escopo.AcessoIrrestrito)
            {
                GarantirAcessoProjeto(escopo, projetoFiltro.Value);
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
