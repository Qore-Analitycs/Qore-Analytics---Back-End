namespace QoreAnalytics.Exceptions
{
    public class DomainException : Exception
    {
        public DomainException(string mensagem) : base(mensagem) { }
    }

    public class SiteIndevidoException : DomainException
    {
        public string Categoria { get; }

        public SiteIndevidoException(string categoria, string mensagem)
            : base(mensagem)
        {
            Categoria = string.IsNullOrWhiteSpace(categoria) ? "INDEVIDO" : categoria.Trim().ToUpperInvariant();
        }
    }
}
