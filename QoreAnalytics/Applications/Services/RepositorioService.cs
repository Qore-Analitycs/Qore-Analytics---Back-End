using QoreAnalytics.DTOs.RepositorioDto;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using QoreAnalytics.Repositories;

namespace QoreAnalytics.Applications.Services
{
    public class RepositorioService
    {
        private readonly IRepositorioRepository _repositorioRepository;
        private readonly IProjetoRepository _projetoRepository;
        private readonly IAppCacheService? _cache;

        public RepositorioService(
            IRepositorioRepository repositorioRepository,
            IProjetoRepository projetoRepository,
            IAppCacheService? cache = null)
        {
            _repositorioRepository = repositorioRepository;
            _projetoRepository = projetoRepository;
            _cache = cache;
        }

        public void criarRepositorio(CriarRepositorioDto repositorio)
        {
            if (repositorio == null)
            {
                throw new DomainException("Informe os dados do repositório.");
            }

            if (repositorio.ProjetoId <= 0 || _projetoRepository.ObterPorId(repositorio.ProjetoId) == null)
            {
                throw new DomainException($"Projeto com ID {repositorio.ProjetoId} não encontrado.");
            }

            var url = (repositorio.UrlRepositorio ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(url) ||
                url.Length > 255 ||
                !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new DomainException("Informe uma URL de repositório válida (http:// ou https://, máximo 255 caracteres).");
            }

            var branch = string.IsNullOrWhiteSpace(repositorio.BranchPadrao)
                ? "main"
                : repositorio.BranchPadrao.Trim();
            if (branch.Length > 100)
            {
                throw new DomainException("O nome da branch padrão deve ter no máximo 100 caracteres.");
            }

            var hashCommit = string.IsNullOrWhiteSpace(repositorio.HashCommit)
                ? null
                : repositorio.HashCommit.Trim();

            TbRepositoriosGit repositoriosGit = new TbRepositoriosGit
            {
                UrlRepositorio = url,
                SegredoWebhookCriptografado = string.IsNullOrWhiteSpace(repositorio.Webhook)
                    ? string.Empty
                    : repositorio.Webhook.Trim(),
                BranchPadrao = branch,
                ProjetoId = repositorio.ProjetoId,
                HashCommit = hashCommit
            };

            _repositorioRepository.criarRepositorio(repositoriosGit);
            _cache?.InvalidateNamespace(CacheNamespaces.Projetos, CacheNamespaces.Empresas);
        }

        public List<ListarRepositorioDto> listarRepositorios(EscopoAcessoUsuario? escopo = null)
        {
            IEnumerable<TbRepositoriosGit> repositoriosGits = _repositorioRepository.listarRepositorios();

            if (escopo != null && !escopo.AcessoIrrestrito)
            {
                repositoriosGits = repositoriosGits.Where(r => escopo.PodeAcessarProjeto(r.ProjetoId));
            }

            return repositoriosGits.Select(r => new ListarRepositorioDto
            {
                UrlRepositorio = r.UrlRepositorio,
                Webhook = string.IsNullOrWhiteSpace(r.SegredoWebhookCriptografado) ? string.Empty : "***",
                BranchPadrao = r.BranchPadrao,
                Id = r.Id,
                ProjetoId = r.ProjetoId
            }).ToList();
        }

        public void deletarRepositorio(int id)
        {
            TbRepositoriosGit? repositorio = _repositorioRepository.listarRepositorios().FirstOrDefault(r => r.Id == id);

            if (repositorio == null)
            {
                throw new KeyNotFoundException("Repositório não encontrado.");
            }

            _repositorioRepository.deletarRepositorio(id);
            _cache?.InvalidateNamespace(CacheNamespaces.Projetos, CacheNamespaces.Empresas);
        }
    }
}
