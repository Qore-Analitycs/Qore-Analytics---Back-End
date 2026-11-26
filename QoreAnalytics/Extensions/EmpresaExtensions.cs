using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace QoreAnalytics.Enums;

public static class TpEmpresaExtensions
{
    public static string NomeExibicao<T>(this T valor) where T : struct, Enum
    {
        var membro = typeof(T).GetMember(valor.ToString()).FirstOrDefault();
        return membro?.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? valor.ToString();
    }
}