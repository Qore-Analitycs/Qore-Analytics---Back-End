namespace QoreAnalytics.Interfaces
{
    public interface IGerarPromptRepository
    {
        public Task<string> GerarPassos(string prompt);
    }
}
