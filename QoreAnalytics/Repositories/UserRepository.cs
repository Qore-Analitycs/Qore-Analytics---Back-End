using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Trace;
using QoreAnalytics.Context;
using QoreAnalytics.DTOs.PaginadoDto.UsuarioPaginadoDto;
using QoreAnalytics.DTOs.UserDto;
using QoreAnalytics.Enums;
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

        public void AlterarFoto(Guid usuarioId, string caminho)
        {
            _context.TbUsuarios
                .Where(u => u.Id == usuarioId)
                .ExecuteUpdate(s => s.SetProperty(u => u.FotoCaminho, caminho));
        }

        public void AlterarUsuario(TbUsuario usuario)
        {
            TbUsuario? usuarioExistente = _context.Find<TbUsuario>(usuario.Id);
            if (usuarioExistente != null)
            {
                usuarioExistente.Nome = usuario.Nome;
                usuarioExistente.Email = usuario.Email;
                usuarioExistente.HashSenha = usuario.HashSenha;

                _context.SaveChanges();
            }
        }

        public void AtivarUsuario(Guid id)
        {
            TbUsuario? usuario = _context.TbUsuarios.Find(id);

            usuario?.EstaAtivo = true;

            _context.SaveChanges();
        }

        public void CriarUsuario(TbUsuario usuario)
        {
            _context.TbUsuarios.Add(usuario);
            _context.SaveChanges();
        }

        public void DesativarUsuario(Guid id)
        {
            TbUsuario? usuario = _context.TbUsuarios.Find(id);

            usuario?.EstaAtivo = false;

            _context.SaveChanges();
        }
        public TbUsuario? ObterUsuarioPorEmail(string email)
        {
            return _context.TbUsuarios.Include(u => u.Perfil).FirstOrDefault(u => u.Email == email);
        }

        public TbUsuario? ObterUsuarioPorId(Guid id)
        {
            return _context.TbUsuarios.Include(u => u.Perfil).FirstOrDefault(u => u.Id == id);
        }

        public UsuarioPaginadoDto ObterUsuarios(
    int pagina, int tamanhoPagina, string? nome, int? cargo, bool? status, TpEmpresa? empresa)
        {
            var query = _context.TbUsuarios
                .Include(u => u.Perfil)
                .AsNoTracking()
                .AsQueryable();

            if (status.HasValue)
                query = query.Where(u => u.EstaAtivo == status.Value);

            if (cargo.HasValue)
                query = query.Where(u => u.PerfilId == cargo.Value);

            if (!string.IsNullOrWhiteSpace(nome))
                query = query.Where(u => EF.Functions.ILike(u.Nome, $"%{nome}%"));

            if (empresa.HasValue)
                query = query.Where(u => u.Empresa == empresa.Value);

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
                Itens = itens.Select(u => new ListarUsuarioDto
                {
                    Id = u.Id,
                    Nome = u.Nome,
                    Email = u.Email,
                    Ativo = u.EstaAtivo,
                    Cargo = new CargoDto { Id = u.PerfilId, Nome = u.Perfil.Nome.ToString() },
                    Empresa = u.Empresa.NomeExibicao(),
                    EmpresaId = (int)u.Empresa,
                    Imagem = u.FotoCaminho != null ? $"https://localhost:7268{u.FotoCaminho}" : null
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
