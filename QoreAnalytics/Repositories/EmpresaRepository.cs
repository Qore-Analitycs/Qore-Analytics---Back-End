using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
using QoreAnalytics.Enums;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using System.Globalization;
using System.Text;

namespace QoreAnalytics.Repositories
{
    public class EmpresaRepository : IEmpresaRepository
    {
        private static readonly DateTime DataPadraoSistema = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private readonly QaAnalitycsContext _context;

        public EmpresaRepository(QaAnalitycsContext context)
        {
            _context = context;
        }

        public List<EmpresaRegistro> Listar()
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            var porId = new Dictionary<int, EmpresaRegistro>();

            foreach (var valor in Enum.GetValues<TpEmpresa>())
            {
                var id = (int)valor;
                porId[id] = new EmpresaRegistro
                {
                    Id = id,
                    Nome = valor.NomeExibicao(),
                    Codigo = valor.ToString(),
                    CriadoEm = DataPadraoSistema
                };
            }

            try
            {
                var registrosBanco = _context.TbEmpresas
                    .AsNoTracking()
                    .OrderBy(e => e.Id)
                    .ToList();

                foreach (var e in registrosBanco)
                {
                    if (e.Id > 0 && !string.IsNullOrWhiteSpace(e.Nome))
                    {
                        porId[e.Id] = new EmpresaRegistro
                        {
                            Id = e.Id,
                            Nome = e.Nome.Trim(),
                            Codigo = string.IsNullOrWhiteSpace(e.Codigo) ? GerarCodigo(e.Nome) : e.Codigo.Trim(),
                            CriadoEm = e.CriadoEm
                        };
                    }
                }
            }
            catch
            {
                // Se o banco estiver temporariamente inacessível, mantém as 3 empresas base
            }

            return porId.Values.OrderBy(e => e.Id).ToList();
        }

        public EmpresaRegistro? ObterPorId(int id)
        {
            return id <= 0 ? null : Listar().FirstOrDefault(e => e.Id == id);
        }

        public EmpresaRegistro? ObterPorReferencia(string? referencia)
        {
            if (string.IsNullOrWhiteSpace(referencia)) return null;
            var termo = referencia.Trim();
            var empresas = Listar();

            if (int.TryParse(termo, out var id))
                return empresas.FirstOrDefault(e => e.Id == id);

            var norm = NormalizarTexto(termo);
            var cod = GerarCodigo(termo);
            return empresas.FirstOrDefault(e =>
                NormalizarTexto(e.Nome).Equals(norm, StringComparison.OrdinalIgnoreCase) ||
                e.Codigo.Equals(termo, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(cod) && e.Codigo.Equals(cod, StringComparison.OrdinalIgnoreCase)));
        }

        public bool NomeExiste(string nome)
        {
            var norm = NormalizarTexto(nome);
            var cod = GerarCodigo(nome);
            return Listar().Any(e =>
                NormalizarTexto(e.Nome).Equals(norm, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(cod) && e.Codigo.Equals(cod, StringComparison.OrdinalIgnoreCase)));
        }

        public EmpresaRegistro Adicionar(string nome)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            var nomeLimpo = nome.Trim();
            var codigo = GerarCodigo(nomeLimpo);
            if (string.IsNullOrWhiteSpace(codigo))
            {
                codigo = $"EMP_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
            }
            var agora = DateTime.UtcNow;

            var entidade = new TbEmpresa
            {
                Nome = nomeLimpo,
                Codigo = codigo,
                CriadoEm = agora
            };

            _context.TbEmpresas.Add(entidade);
            _context.SaveChanges();

            return new EmpresaRegistro
            {
                Id = entidade.Id,
                Nome = entidade.Nome,
                Codigo = entidade.Codigo,
                CriadoEm = entidade.CriadoEm
            };
        }

        private static string GerarCodigo(string nome)
        {
            var semAcento = NormalizarTexto(nome).ToUpperInvariant();
            var sb = new StringBuilder(semAcento.Length);
            bool ultimoSublinhado = false;

            foreach (var c in semAcento)
            {
                if (char.IsLetterOrDigit(c))
                {
                    sb.Append(c);
                    ultimoSublinhado = false;
                }
                else if (!ultimoSublinhado && sb.Length > 0)
                {
                    sb.Append('_');
                    ultimoSublinhado = true;
                }
            }

            return sb.ToString().Trim('_');
        }

        private static string NormalizarTexto(string valor)
        {
            var formD = valor.Trim().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(formD.Length);
            foreach (var c in formD)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
