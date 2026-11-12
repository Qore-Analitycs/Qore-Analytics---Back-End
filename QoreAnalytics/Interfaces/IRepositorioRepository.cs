using QoreAnalytics.Models;

namespace QoreAnalytics.Interfaces
{
    public interface IRepositorioRepository
    {
        public List<TbRepositoriosGit> listarRepositorios();
        public void criarRepositorio(TbRepositoriosGit repositorio);
        public void atualizarRepositorio(TbRepositoriosGit repositorio);
        public void deletarRepositorio(int id);
    }
}
