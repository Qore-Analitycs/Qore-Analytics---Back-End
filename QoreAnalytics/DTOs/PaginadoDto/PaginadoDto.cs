namespace QoreAnalytics.DTOs.PaginadoDto
{
    public class PaginadoDto<T>
    {
        public int TotalItens { get; set; }
        public List<T> Itens { get; set; } = new();
        //public int Pagina { get; set; }
        //public int TamanhoPagina { get; set; }
        //public int TotalPaginas => (int)Math.Ceiling(TotalItens / (double)TamanhoPagina);
    }
}
