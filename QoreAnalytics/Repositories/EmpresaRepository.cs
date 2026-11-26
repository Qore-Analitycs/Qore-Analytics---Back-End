using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
using QoreAnalytics.Enums;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace QoreAnalytics.Repositories
{
    public class EmpresaRepository : IEmpresaRepository
    {
        private const string AcaoEmpresaCadastro = "EMPRESA_CADASTRO";
        private static readonly DateTime DataPadraoSistema = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private readonly QaAnalitycsContext _context;

        public EmpresaRepository(QaAnalitycsContext context)
        {
            _context = context;
        }

        public List<EmpresaRegistro> Listar()
        {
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

            var registrosBanco = _context.TbLogsAuditoria
                .AsNoTracking()
                .Where(l => l.NomeAcao == AcaoEmpresaCadastro)
                .OrderBy(l => l.Id)
                .ToList();

            foreach (var log in registrosBanco)
            {
                var item = Deserializar(log.DadosDetalhesJson, log.CriadoEm);
                if (item != null && item.Id > 0 && !string.IsNullOrWhiteSpace(item.Nome))
                {
                    porId[item.Id] = item;
                }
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
            return empresas.FirstOrDefault(e =>
                NormalizarTexto(e.Nome).Equals(norm, StringComparison.OrdinalIgnoreCase) ||
                e.Codigo.Equals(termo, StringComparison.OrdinalIgnoreCase));
        }

        public bool NomeExiste(string nome)
        {
            var norm = NormalizarTexto(nome);
            return Listar().Any(e => NormalizarTexto(e.Nome).Equals(norm, StringComparison.OrdinalIgnoreCase));
        }

        public EmpresaRegistro Adicionar(string nome)
        {
            var nomeLimpo = nome.Trim();
            var existentes = Listar();
            var proximoId = Math.Max(3, existentes.Max(e => e.Id)) + 1;
            var agora = DateTime.UtcNow;

            var registro = new EmpresaRegistro
            {
                Id = proximoId,
                Nome = nomeLimpo,
                Codigo = GerarCodigo(nomeLimpo),
                CriadoEm = agora
            };

            _context.TbLogsAuditoria.Add(new TbLogsAuditorium
            {
                CriadoEm = agora,
                UsuarioId = null,
                EnderecoIp = IPAddress.Loopback,
                NomeAcao = AcaoEmpresaCadastro,
                RecursoAfetado = $"empresas/{proximoId}",
                DadosDetalhesJson = JsonSerializer.Serialize(registro)
            });

            _context.SaveChanges();
            return registro;
        }

        private static EmpresaRegistro? Deserializar(string? json, DateTime criadoEmFallback)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                var item = JsonSerializer.Deserialize<EmpresaRegistro>(json);
                if (item != null && item.CriadoEm == default)
                {
                    item.CriadoEm = criadoEmFallback;
                }
                return item;
            }
            catch
            {
                return null;
            }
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
