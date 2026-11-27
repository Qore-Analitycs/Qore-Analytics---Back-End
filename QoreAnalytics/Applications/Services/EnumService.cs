using QoreAnalytics.DTOs.EnumDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Applications.Services
{
    public class EnumService
    {
        private static readonly Dictionary<string, Func<List<EnumDto>>> _enums =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["empresas"] = Opcoes<TpEmpresa>,
                ["tipos-teste"] = Opcoes<TpTipoTeste>,
                ["tipos-midia"] = Opcoes<TpTipoMidia>,
            };

        private readonly IEmpresaRepository? _empresaRepository;

        public EnumService(IEmpresaRepository? empresaRepository = null)
        {
            _empresaRepository = empresaRepository;
        }

        public List<EnumDto>? Obter(string nome)
        {
            if (string.Equals(nome, "empresas", StringComparison.OrdinalIgnoreCase) && _empresaRepository != null)
            {
                return _empresaRepository.Listar()
                    .Select(e => new EnumDto { Id = e.Id, Value = e.Nome })
                    .ToList();
            }

            return _enums.TryGetValue(nome, out var fabrica) ? fabrica() : null;
        }

        public IReadOnlyCollection<string> Nomes() => _enums.Keys;

        private static List<EnumDto> Opcoes<T>() where T : struct, Enum =>
            Enum.GetValues<T>()
                .Select(e => new EnumDto { Id = Convert.ToInt32(e), Value = e.NomeExibicao() })
                .ToList();
    }
}