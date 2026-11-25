namespace QoreAnalytics.Enums;

public static class TpEmpresaExtensions
{
    public static string NomeExibicao(this TpEmpresa empresa) => empresa switch
    {
        TpEmpresa.ALFA_SOLUCOES => "Alfa Soluções",
        TpEmpresa.BETA_SISTEMAS => "Beta Sistemas",
        TpEmpresa.GAMA_TECNOLOGIA => "Gama Tecnologia",
        _ => empresa.ToString()
    };
}