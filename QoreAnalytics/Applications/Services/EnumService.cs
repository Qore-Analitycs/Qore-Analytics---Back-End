using QoreAnalytics.DTOs.EnumDto;
using QoreAnalytics.Enums;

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

        public List<EnumDto>? Obter(string nome) =>
            _enums.TryGetValue(nome, out var fabrica) ? fabrica() : null;

        public IReadOnlyCollection<string> Nomes() => _enums.Keys;

        private static List<EnumDto> Opcoes<T>() where T : struct, Enum =>
            Enum.GetValues<T>()
                .Select(e => new EnumDto { Id = Convert.ToInt32(e), Value = e.NomeExibicao()})
                .ToList();
    }
}