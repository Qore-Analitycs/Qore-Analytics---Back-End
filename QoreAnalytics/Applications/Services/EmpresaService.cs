using QoreAnalytics.DTOs.EmpresaDto;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Applications.Services
{
    public class EmpresaService
    {
        private readonly IEmpresaRepository _empresaRepository;
        private readonly IProjetoRepository _projetoRepository;

        public EmpresaService(
            IEmpresaRepository empresaRepository,
            IProjetoRepository projetoRepository)
        {
            _empresaRepository = empresaRepository;
            _projetoRepository = projetoRepository;
        }

        public List<ListarEmpresaDTO> Listar(string? nome = null)
        {
            var empresas = _empresaRepository.Listar();
            var projetos = _projetoRepository.Listar();
            var metadados = _projetoRepository.ObterMetadadosProjetos(projetos);

            var contagemPorEmpresa = projetos
                .Select(p => metadados.TryGetValue(p.Id, out var m)
                    ? m.EmpresaId
                    : (int)(p.Usuarios.FirstOrDefault()?.Empresa ?? Enums.TpEmpresa.ALFA_SOLUCOES))
                .GroupBy(id => id)
                .ToDictionary(g => g.Key, g => g.Count());

            IEnumerable<EmpresaRegistro> filtradas = empresas;
            if (!string.IsNullOrWhiteSpace(nome))
            {
                var termo = nome.Trim();
                filtradas = filtradas.Where(e => e.Nome.Contains(termo, StringComparison.OrdinalIgnoreCase));
            }

            return filtradas
                .Select(e => new ListarEmpresaDTO
                {
                    Id = e.Id,
                    Nome = e.Nome,
                    Value = e.Nome,
                    Codigo = e.Codigo,
                    CriadoEm = e.CriadoEm,
                    TotalProjetos = contagemPorEmpresa.GetValueOrDefault(e.Id, 0)
                })
                .ToList();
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
            return new ListarEmpresaDTO
            {
                Id = criada.Id,
                Nome = criada.Nome,
                Value = criada.Nome,
                Codigo = criada.Codigo,
                CriadoEm = criada.CriadoEm,
                TotalProjetos = 0
            };
        }
    }
}
