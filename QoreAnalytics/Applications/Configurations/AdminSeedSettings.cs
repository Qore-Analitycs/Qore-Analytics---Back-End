using Microsoft.Extensions.Configuration;

namespace QoreAnalytics.Applications.Configurations
{
    /// <summary>
    /// Configurações de bootstrap do usuário administrador via variáveis de ambiente (ex.: Easypanel).
    /// </summary>
    public class AdminSeedSettings
    {
        public string Nome { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Senha { get; set; } = string.Empty;
        public bool AtualizarSeExistir { get; set; } = true;

        public void AplicarAliasesAmbiente(IConfiguration configuration)
        {
            if (string.IsNullOrWhiteSpace(Nome))
            {
                Nome = configuration["ADMIN_SEED_NOME"] ?? string.Empty;
            }

            if (string.IsNullOrWhiteSpace(Email))
            {
                Email = configuration["ADMIN_SEED_EMAIL"] ?? string.Empty;
            }

            if (string.IsNullOrWhiteSpace(Senha))
            {
                Senha = configuration["ADMIN_SEED_SENHA"] ?? string.Empty;
            }

            var atualizarAlias = configuration["ADMIN_SEED_ATUALIZAR"];
            if (!string.IsNullOrWhiteSpace(atualizarAlias) && bool.TryParse(atualizarAlias, out var flag))
            {
                AtualizarSeExistir = flag;
            }
        }
    }
}
