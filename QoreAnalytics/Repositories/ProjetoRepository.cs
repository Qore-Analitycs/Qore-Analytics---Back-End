using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
using QoreAnalytics.Enums;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using System.Net;
using System.Text.Json;

namespace QoreAnalytics.Repositories
{
    public class ProjetoRepository : IProjetoRepository
    {
        private const string AcaoProjetoMeta = "PROJETO_META";
        private readonly QaAnalitycsContext _context;

        public ProjetoRepository(QaAnalitycsContext context)
        {
            _context = context;
        }

        public List<TbProjeto> Listar()
        {
            return _context.TbProjetos
                .Include(p => p.Usuarios)
                    .ThenInclude(u => u.Perfil)
                .AsNoTracking()
                .OrderByDescending(p => p.CriadoEm)
                .ToList();
        }

        public TbProjeto? ObterPorId(int id)
        {
            return _context.TbProjetos
                .Include(p => p.Usuarios)
                    .ThenInclude(u => u.Perfil)
                .FirstOrDefault(p => p.Id == id);
        }

        public bool NomeExiste(string nome, int? idIgnorar = null)
        {
            string nomeLimpo = nome.Trim().ToLower();
            return _context.TbProjetos
                .Any(p => p.Nome.ToLower() == nomeLimpo && (!idIgnorar.HasValue || p.Id != idIgnorar.Value));
        }

        public void Adicionar(TbProjeto projeto)
        {
            _context.TbProjetos.Add(projeto);
            _context.SaveChanges();
        }

        public void Atualizar(TbProjeto projeto)
        {
            _context.SaveChanges();
        }

        public void Remover(TbProjeto projeto)
        {
            _context.TbProjetos.Remove(projeto);
            _context.SaveChanges();
        }

        public List<TbUsuario> ObterUsuariosPorIds(List<Guid> ids)
        {
            return _context.TbUsuarios
                .Include(u => u.Perfil)
                .Where(u => ids.Contains(u.Id) && u.EstaAtivo)
                .ToList();
        }

        public Dictionary<int, (TpEmpresa Empresa, bool Ativo)> ObterMetadadosProjetos(IEnumerable<TbProjeto> projetos)
        {
            var lista = projetos.ToList();
            if (lista.Count == 0)
                return new Dictionary<int, (TpEmpresa, bool)>();

            var recursos = lista.Select(p => FormatarRecurso(p.Id)).ToList();
            var registros = _context.TbLogsAuditoria
                .AsNoTracking()
                .Where(l => l.NomeAcao == AcaoProjetoMeta && recursos.Contains(l.RecursoAfetado))
                .OrderByDescending(l => l.Id)
                .ToList();

            var metaPorRecurso = registros
                .GroupBy(l => l.RecursoAfetado)
                .ToDictionary(g => g.Key, g => g.First().DadosDetalhesJson);

            var resultado = new Dictionary<int, (TpEmpresa, bool)>(lista.Count);
            foreach (var p in lista)
            {
                metaPorRecurso.TryGetValue(FormatarRecurso(p.Id), out var json);
                resultado[p.Id] = ExtrairMetadados(json, p);
            }

            return resultado;
        }

        public (TpEmpresa Empresa, bool Ativo) ObterMetadadosProjeto(TbProjeto projeto)
        {
            var dict = ObterMetadadosProjetos(new[] { projeto });
            return dict.TryGetValue(projeto.Id, out var meta)
                ? meta
                : (projeto.Usuarios.FirstOrDefault()?.Empresa ?? TpEmpresa.ALFA_SOLUCOES, true);
        }

        public void SalvarMetadadosProjeto(int projetoId, TpEmpresa empresa, bool ativo)
        {
            var recurso = FormatarRecurso(projetoId);
            var payload = JsonSerializer.Serialize(new ProjetoMetaPayload
            {
                ProjetoId = projetoId,
                Empresa = (int)empresa,
                Ativo = ativo
            });

            var existente = _context.TbLogsAuditoria
                .Where(l => l.NomeAcao == AcaoProjetoMeta && l.RecursoAfetado == recurso)
                .OrderByDescending(l => l.Id)
                .FirstOrDefault();

            if (existente != null)
            {
                existente.DadosDetalhesJson = payload;
                existente.CriadoEm = DateTime.UtcNow;
            }
            else
            {
                _context.TbLogsAuditoria.Add(new TbLogsAuditorium
                {
                    CriadoEm = DateTime.UtcNow,
                    UsuarioId = null,
                    EnderecoIp = IPAddress.Loopback,
                    NomeAcao = AcaoProjetoMeta,
                    RecursoAfetado = recurso,
                    DadosDetalhesJson = payload
                });
            }

            _context.SaveChanges();
        }

        private static string FormatarRecurso(int projetoId) => $"projetos/{projetoId}";

        private static (TpEmpresa Empresa, bool Ativo) ExtrairMetadados(string? json, TbProjeto projeto)
        {
            var empresaFallback = projeto.Usuarios.FirstOrDefault()?.Empresa ?? TpEmpresa.ALFA_SOLUCOES;
            if (string.IsNullOrWhiteSpace(json))
                return (empresaFallback, true);

            try
            {
                var meta = JsonSerializer.Deserialize<ProjetoMetaPayload>(json);
                if (meta == null)
                    return (empresaFallback, true);

                var emp = Enum.IsDefined(typeof(TpEmpresa), meta.Empresa)
                    ? (TpEmpresa)meta.Empresa
                    : empresaFallback;
                return (emp, meta.Ativo);
            }
            catch
            {
                return (empresaFallback, true);
            }
        }

        private sealed class ProjetoMetaPayload
        {
            public int ProjetoId { get; set; }
            public int Empresa { get; set; }
            public bool Ativo { get; set; } = true;
        }
    }
}