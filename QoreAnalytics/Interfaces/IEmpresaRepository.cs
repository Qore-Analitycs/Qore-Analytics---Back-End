namespace QoreAnalytics.Interfaces
{
    public sealed class EmpresaRegistro
    {
        public int Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string Codigo { get; set; } = string.Empty;
        public DateTime CriadoEm { get; set; }
    }

    public interface IEmpresaRepository
    {
        List<EmpresaRegistro> Listar();
        EmpresaRegistro? ObterPorId(int id);
        EmpresaRegistro? ObterPorReferencia(string? referencia);
        bool NomeExiste(string nome);
        EmpresaRegistro Adicionar(string nome);
    }
}
