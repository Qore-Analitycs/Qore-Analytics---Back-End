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
        private readonly IAppCacheService? _cache;

        public EnumService(IEmpresaRepository? empresaRepository = null, IAppCacheService? cache = null)
        {
            _empresaRepository = empresaRepository;
            _cache = cache;
        }

        public List<EnumDto>? Obter(string nome)
        {
            if (string.Equals(nome, "empresas", StringComparison.OrdinalIgnoreCase) && _empresaRepository != null)
            {
                return _cache != null
                    ? _cache.GetOrCreate(CacheNamespaces.Enums, "empresas", () => CarregarEmpresasEnum(_empresaRepository))
                    : CarregarEmpresasEnum(_empresaRepository);
            }

            return _enums.TryGetValue(nome, out var fabrica) ? fabrica() : null;
        }

        private static List<EnumDto> CarregarEmpresasEnum(IEmpresaRepository repo) =>
            repo.Listar()
                .Select(e => new EnumDto { Id = e.Id, Value = e.Nome })
                .ToList();

        public IReadOnlyCollection<string> Nomes() => _enums.Keys;

        private static List<EnumDto> Opcoes<T>() where T : struct, Enum =>
            Enum.GetValues<T>()
                .Select(e => new EnumDto { Id = Convert.ToInt32(e), Value = e.NomeExibicao() })
                .ToList();
    }
}