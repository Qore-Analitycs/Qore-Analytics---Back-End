namespace QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto
{
    public class PassoTesteDto
    {
        public int Id { get; set; }
        public string Titulo { get; set; } = "";
        public string Acao { get; set; } = "";
        public string Alvo { get; set; } = "";
        public string Descricao { get; set; } = "";
        public string DadosTeste { get; set; } = "";
        public string ResultadoEsperado { get; set; } = "";
        public bool CriterioMinimo { get; set; }

        public string ObterCodigo(int numeroPasso) => $"TC-{numeroPasso:D2}";

        public string ObterTituloNormalizado(int numeroPasso)
        {
            if (!string.IsNullOrWhiteSpace(Titulo))
            {
                return Titulo.Trim();
            }

            if (!string.IsNullOrWhiteSpace(Descricao))
            {
                var texto = Descricao.Trim();
                return texto.Length <= 65 ? texto : texto[..65].TrimEnd() + "...";
            }

            return $"Passo {numeroPasso}";
        }

        public string ObterAcaoNormalizada()
        {
            if (!string.IsNullOrWhiteSpace(Acao))
            {
                return Acao.Trim().ToLowerInvariant();
            }

            var d = (Descricao ?? string.Empty).Trim().ToLowerInvariant();
            if (d.StartsWith("naveg") || d.StartsWith("acess") || d.StartsWith("abrir")) return "navegar";
            if (d.StartsWith("preench") || d.StartsWith("digit") || d.StartsWith("inform") || d.StartsWith("inser")) return "preencher";
            if (d.StartsWith("selecion") || d.StartsWith("escolh")) return "selecionar";
            if (d.StartsWith("clic") || d.StartsWith("acion") || d.StartsWith("pression")) return "clicar";
            if (d.StartsWith("verific") || d.StartsWith("valid") || d.StartsWith("confirm") || d.StartsWith("checar")) return "verificar";
            return "interagir";
        }
    }
}
