using System;
using QoreAnalytics.Enums;

namespace QoreAnalytics.Applications.Autentication
{
    /// <summary>
    /// Declara quais perfis (roles) podem acessar o endpoint protegido pelo middleware RBAC.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class ExigirPerfisAttribute : Attribute
    {
        public TpPerfilUsuario[] PerfisPermitidos { get; }

        public ExigirPerfisAttribute(params TpPerfilUsuario[] perfisPermitidos)
        {
            PerfisPermitidos = perfisPermitidos ?? Array.Empty<TpPerfilUsuario>();
        }
    }
}
