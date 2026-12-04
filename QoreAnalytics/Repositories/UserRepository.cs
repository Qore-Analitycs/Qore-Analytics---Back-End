using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
using QoreAnalytics.DTOs.PaginadoDto.UsuarioPaginadoDto;
using QoreAnalytics.DTOs.UserDto;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;

namespace QoreAnalytics.Repositories
{
    public class UserRepository : IUserRepository
    {
        private readonly QaAnalitycsContext _context;

        public UserRepository(QaAnalitycsContext context)
        {
            _context = context;
        }

        public void AlterarFoto(Guid usuarioId, string? caminho)
        {
            _context.TbUsuarios
                .Where(u => u.Id == usuarioId)
                .ExecuteUpdate(s => s.SetProperty(u => u.FotoCaminho, caminho));
        }

        public void AlterarUsuario(TbUsuario usuario)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            TbUsuario? usuarioExistente = _context.Find<TbUsuario>(usuario.Id);
            if (usuarioExistente != null)
            {
                usuarioExistente.Nome = usuario.Nome;
                usuarioExistente.Email = usuario.Email;
                usuarioExistente.HashSenha = usuario.HashSenha;
                usuarioExistente.PerfilId = usuario.PerfilId;

                _context.SaveChanges();
            }
        }

        public void AtivarUsuario(Guid id)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            TbUsuario? usuario = _context.TbUsuarios.Find(id);

            if (usuario != null)
            {
                usuario.EstaAtivo = true;
                _context.SaveChanges();
            }
        }

        public void CriarUsuario(TbUsuario usuario)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            _context.TbUsuarios.Add(usuario);
            _context.SaveChanges();
        }

        public TbPerfi? ObterPerfilPorId(short perfilId)
        {
            return _context.TbPerfis.AsNoTracking().FirstOrDefault(p => p.Id == perfilId);
        }

        public bool ProjetoExiste(int projetoId)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);
            return _context.TbProjetos.AsNoTracking().Any(p => p.Id == projetoId);
        }

        public HashSet<int> ObterProjetosExistentes(IEnumerable<int> projetoIds)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);
            var ids = projetoIds.Where(id => id > 0).Distinct().ToList();
            if (ids.Count == 0)
            {
                return new HashSet<int>();
            }

            return _context.TbProjetos
                .AsNoTracking()
                .Where(p => ids.Contains(p.Id))
                .Select(p => p.Id)
                .ToHashSet();
        }

        public void DefinirProjetoUnico(Guid usuarioId, int? projetoId)
        {
            DefinirProjetosUsuario(
                usuarioId,
                projetoId is > 0 ? new[] { projetoId.Value } : Array.Empty<int>());
        }

        public void DefinirProjetosUsuario(Guid usuarioId, IEnumerable<int> projetoIds)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            var idsValidos = projetoIds
                .Where(id => id > 0)
                .Distinct()
                .ToList();

            if (_context.Database.CurrentTransaction != null)
            {
                ExecutarDefinirProjetos(usuarioId, idsValidos);
                return;
            }

            var strategy = _context.Database.CreateExecutionStrategy();
            strategy.Execute(() =>
            {
                using var tx = _context.Database.BeginTransaction();
                ExecutarDefinirProjetos(usuarioId, idsValidos);
                tx.Commit();
            });
        }

        private void ExecutarDefinirProjetos(Guid usuarioId, List<int> idsValidos)
        {
            _context.TbProjetosUsuarios
                .Where(pu => pu.UsuarioId == usuarioId)
                .ExecuteDelete();

            if (idsValidos.Count > 0)
            {
                var agora = DateTime.UtcNow;
                foreach (var projetoId in idsValidos)
                {
                    _context.TbProjetosUsuarios.Add(new TbProjetosUsuario
                    {
                        ProjetoId = projetoId,
                        UsuarioId = usuarioId,
                        AtribuidoEm = agora
                    });
                }

                _context.SaveChanges();
            }
        }

        public void DesativarUsuario(Guid id)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            TbUsuario? usuario = _context.TbUsuarios.Find(id);

            if (usuario != null)
            {
                usuario.EstaAtivo = false;
                _context.SaveChanges();
            }
        }

        public TbUsuario? ObterUsuarioPorEmail(string email)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            var emailNorm = (email ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(emailNorm))
            {
                return null;
            }

            return _context.TbUsuarios
                .Include(u => u.Perfil)
                .Include(u => u.TbProjetosUsuarios)
                    .ThenInclude(pu => pu.Projeto)
                .FirstOrDefault(u => u.Email.ToLower() == emailNorm);
        }

        public TbUsuario? ObterUsuarioPorId(Guid id)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            return _context.TbUsuarios
                .Include(u => u.Perfil)
                .Include(u => u.TbProjetosUsuarios)
                    .ThenInclude(pu => pu.Projeto)
                .FirstOrDefault(u => u.Id == id);
        }

        public UsuarioPaginadoDto ObterUsuarios(
            int pagina, int tamanhoPagina, string? nome, int? cargo, bool? status, int? projetoId)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            var query = _context.TbUsuarios
                .Include(u => u.Perfil)
                .Include(u => u.TbProjetosUsuarios)
                    .ThenInclude(pu => pu.Projeto)
                .AsNoTracking()
                .AsQueryable();

            if (status.HasValue)
                query = query.Where(u => u.EstaAtivo == status.Value);

            if (cargo.HasValue)
                query = query.Where(u => u.PerfilId == cargo.Value);

            if (!string.IsNullOrWhiteSpace(nome))
            {
                var nomeLimpo = nome.Trim();
                query = query.Where(u => EF.Functions.ILike(u.Nome, $"%{nomeLimpo}%"));
            }

            if (projetoId.HasValue && projetoId.Value > 0)
                query = query.Where(u => u.TbProjetosUsuarios.Any(pu => pu.ProjetoId == projetoId.Value));

            var total = query.Count();

            var itens = query
                .OrderBy(u => u.Nome)
                .ThenBy(u => u.Id)
                .Skip((pagina - 1) * tamanhoPagina)
                .Take(tamanhoPagina)
                .ToList();

            return new UsuarioPaginadoDto
            {
                TotalItens = total,
                Itens = itens.Select(u =>
                {
                    var vinculos = u.TbProjetosUsuarios
                        .OrderByDescending(pu => pu.AtribuidoEm)
                        .ThenBy(pu => pu.ProjetoId)
                        .ToList();
                    var vinculo = vinculos.FirstOrDefault();

                    return new ListarUsuarioDto
                    {
                        Id = u.Id,
                        Nome = u.Nome,
                        Email = u.Email,
                        Ativo = u.EstaAtivo,
                        Cargo = new CargoDto { Id = u.PerfilId, Nome = u.Perfil.Nome.ToString() },
                        ProjetoId = vinculo?.ProjetoId,
                        Projeto = vinculo?.Projeto?.Nome,
                        Projetos = vinculos
                            .Where(v => v.Projeto != null)
                            .Select(v => new ProjetoResumoUsuarioDto
                            {
                                Id = v.ProjetoId,
                                Nome = v.Projeto.Nome
                            })
                            .ToList(),
                        Imagem = u.FotoCaminho
                    };
                }).ToList()
            };
        }

        public List<ContagemPorCargoDto> ContarPorCargo()
        {
            return _context.TbUsuarios
                .AsNoTracking()
                .GroupBy(u => new { u.PerfilId, u.Perfil.Nome })
                .Select(g => new { g.Key.PerfilId, g.Key.Nome, Quantidade = g.Count() })
                .AsEnumerable() // o ToString() do enum roda em memória
                .Select(x => new ContagemPorCargoDto
                {
                    CargoId = x.PerfilId,
                    Nome = x.Nome.ToString(),
                    Quantidade = x.Quantidade
                })
                .ToList();
        }
    }
}
