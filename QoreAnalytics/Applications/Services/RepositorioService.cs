using QoreAnalytics.DTOs.RepositorioDto;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using QoreAnalytics.Repositories;

namespace QoreAnalytics.Applications.Services
{
    public class RepositorioService
    {
        private readonly IRepositorioRepository _repositorioRepository;

        public RepositorioService(IRepositorioRepository repositorioRepository)
        {
            this._repositorioRepository = repositorioRepository;
        }

        public void criarRepositorio(CriarRepositorioDto repositorio)
        {
            TbRepositoriosGit repositoriosGit = new TbRepositoriosGit
            {
                UrlRepositorio = repositorio.UrlRepositorio,
                SegredoWebhookCriptografado = string.IsNullOrWhiteSpace(repositorio.Webhook)
                    ? string.Empty
                    : repositorio.Webhook.Trim(),
                BranchPadrao = repositorio.BranchPadrao,
                ProjetoId = repositorio.ProjetoId,
                HashCommit = repositorio.HashCommit
            };

            _repositorioRepository.criarRepositorio(repositoriosGit);
        }

        public List<TbRepositoriosGit> listarRepositorios()
        {
            List<TbRepositoriosGit> repositoriosGits = _repositorioRepository.listarRepositorios();

            repositoriosGits.Select(r => new ListarRepositorioDto
            {
                UrlRepositorio = r.UrlRepositorio,
                Webhook = r.SegredoWebhookCriptografado ?? string.Empty,
                BranchPadrao = r.BranchPadrao,
                Id = r.Id,
                ProjetoId = r.ProjetoId
            }).ToList();

            return repositoriosGits;
        }

        public void deletarRepositorio(int id)
        {
            TbRepositoriosGit? repositorio = _repositorioRepository.listarRepositorios().FirstOrDefault(r => r.Id == id);

            if(repositorio == null)
            {
                throw new Exception("Repositório não encontrado.");
            }

            _repositorioRepository.deletarRepositorio(id);
        }
    }
}
