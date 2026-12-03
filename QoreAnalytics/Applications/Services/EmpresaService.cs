using QoreAnalytics.Applications.Conversoes;
using QoreAnalytics.DTOs.EmpresaDto;
using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Applications.Services
{
    public class EmpresaService
    {
        private readonly IEmpresaRepository _empresaRepository;
        private readonly IProjetoRepository _projetoRepository;
        private readonly IAppCacheService? _cache;

        public EmpresaService(
            IEmpresaRepository empresaRepository,
            IProjetoRepository projetoRepository,
            IAppCacheService? cache = null)
        {
            _empresaRepository = empresaRepository;
            _projetoRepository = projetoRepository;
            _cache = cache;
        }

        public List<ListarEmpresaDTO> Listar(string? nome = null)
        {
            var todas = _cache != null
                ? _cache.GetOrCreate(CacheNamespaces.Empresas, "all", CarregarEmpresasComProjetos)
                : CarregarEmpresasComProjetos();

            if (string.IsNullOrWhiteSpace(nome))
            {
                return todas;
            }

            var termo = nome.Trim();
            return todas
                .Where(e => e.Nome.Contains(termo, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        private List<ListarEmpresaDTO> CarregarEmpresasComProjetos()
        {
            var empresas = _empresaRepository.Listar();
            var empresasPorId = empresas.ToDictionary(e => e.Id);
            var (projetos, _) = _projetoRepository.Listar(
    nome: null, empresaId: null, status: null, pagina: 1, tamanhoPagina: int.MaxValue);
            var metadados = _projetoRepository.ObterMetadadosProjetos(projetos);

            var projetosPorEmpresa = projetos
                .Select(p =>
                {
                    var (empId, empNomeMeta, ativo) = metadados.TryGetValue(p.Id, out var m)
                        ? m
                        : ((int)Enums.TpEmpresa.ALFA_SOLUCOES, null, true);

                    var nomeEmp = empresasPorId.TryGetValue(empId, out var empReg)
                        ? empReg.Nome
                        : empNomeMeta;

                    return ProjetoParaDTO.ConverterParaDto(p, empId, nomeEmp, ativo);
                })
                .GroupBy(p => p.EmpresaId)
                .ToDictionary(g => g.Key, g => g.ToList());

            return empresas
                .Select(e => new ListarEmpresaDTO
                {
                    Id = e.Id,
                    Nome = e.Nome,
                    Value = e.Nome,
                    Codigo = e.Codigo,
                    CriadoEm = e.CriadoEm,
                    Projetos = projetosPorEmpresa.TryGetValue(e.Id, out var listaProj)
                        ? listaProj
                        : new List<LerProjetosDTO>()
                })
                .ToList();
        }

        public ListarEmpresaDTO ObterPorId(int id)
        {
            var empresa = Listar().FirstOrDefault(e => e.Id == id)
                ?? throw new KeyNotFoundException($"Empresa com ID {id} não foi encontrada.");

            return empresa;
        }

        public ListarEmpresaDTO Criar(CriarEmpresaDTO dto)
        {
            var nomeLimpo = (dto.Nome ?? string.Empty).Trim();
            if (nomeLimpo.Length < 2 || nomeLimpo.Length > 120 ||
                nomeLimpo.Equals("string", StringComparison.OrdinalIgnoreCase))
            {
                throw new DomainException("O nome da empresa deve ter entre 2 e 120 caracteres.");
            }

            if (_empresaRepository.NomeExiste(nomeLimpo))
            {
                throw new DomainException($"Já existe uma empresa cadastrada com o nome '{nomeLimpo}'.");
            }

            var criada = _empresaRepository.Adicionar(nomeLimpo);
            _cache?.InvalidateNamespace(
                CacheNamespaces.Empresas,
                CacheNamespaces.Enums,
                CacheNamespaces.Projetos,
                CacheNamespaces.Dashboard);

            return new ListarEmpresaDTO
            {
                Id = criada.Id,
                Nome = criada.Nome,
                Value = criada.Nome,
                Codigo = criada.Codigo,
                CriadoEm = criada.CriadoEm,
                Projetos = new List<LerProjetosDTO>()
            };
        }
    }
}
