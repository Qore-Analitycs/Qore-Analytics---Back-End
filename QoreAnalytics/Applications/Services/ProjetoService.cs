using QoreAnalytics.Applications.Conversoes;
using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;

namespace QoreAnalytics.Applications.Services
{
    public class ProjetoService
    {
        private readonly IProjetoRepository _projetoRepository;

        public ProjetoService(IProjetoRepository projetoRepository)
        {
            _projetoRepository = projetoRepository;
        }

        public List<LerProjetosDTO> Listar(
            string? nome = null,
            TpEmpresa? empresa = null,
            bool? status = null)
        {
            List<TbProjeto> listaBanco = _projetoRepository.Listar();
            var metadados = _projetoRepository.ObterMetadadosProjetos(listaBanco);

            var projetos = listaBanco.Select(p =>
            {
                var (emp, ativo) = metadados.TryGetValue(p.Id, out var m)
                    ? m
                    : (p.Usuarios.FirstOrDefault()?.Empresa ?? TpEmpresa.ALFA_SOLUCOES, true);

                return ProjetoParaDTO.ConverterParaDto(p, emp, ativo);
            });

            if (!string.IsNullOrWhiteSpace(nome))
            {
                var termo = nome.Trim();
                projetos = projetos.Where(p => p.Nome.Contains(termo, StringComparison.OrdinalIgnoreCase));
            }

            if (empresa.HasValue)
            {
                var empId = (int)empresa.Value;
                projetos = projetos.Where(p => p.EmpresaId == empId);
            }

            if (status.HasValue)
            {
                projetos = projetos.Where(p => p.Ativo == status.Value);
            }

            return projetos.ToList();
        }

        public LerProjetosDTO ObterPorId(int id)
        {
            TbProjeto projeto = ObterProjetoOuFalhar(id);
            var (empresa, ativo) = _projetoRepository.ObterMetadadosProjeto(projeto);
            return ProjetoParaDTO.ConverterParaDto(projeto, empresa, ativo);
        }

        public LerProjetosDTO Adicionar(CriarProjetoDTO dto)
        {
            ValidarNome(dto.Nome, null);
            List<TbUsuario> usuariosVinculados = ValidarEObterUsuarios(dto.UsuariosIds);
            TpEmpresa empresa = ResolverEmpresaObrigatoria(dto.Empresa, dto.EmpresaId, usuariosVinculados);

            TbProjeto novoProjeto = new TbProjeto
            {
                Nome = dto.Nome.Trim(),
                CriadoEm = DateTime.UtcNow,
                UrlAlvo = string.Empty,
                UrlSwagger = null,
                Usuarios = usuariosVinculados
            };

            _projetoRepository.Adicionar(novoProjeto);
            _projetoRepository.SalvarMetadadosProjeto(novoProjeto.Id, empresa, ativo: true);

            return ProjetoParaDTO.ConverterParaDto(novoProjeto, empresa, ativo: true);
        }

        public LerProjetosDTO Atualizar(int id, AtualizarProjetoDTO dto)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            ValidarNome(dto.Nome, id);

            var (empresaAtual, ativoAtual) = _projetoRepository.ObterMetadadosProjeto(projetoBanco);

            if (dto.UsuariosIds != null)
            {
                List<TbUsuario> usuariosVinculados = ValidarEObterUsuarios(dto.UsuariosIds);
                projetoBanco.Usuarios.Clear();
                foreach (var usuario in usuariosVinculados)
                {
                    projetoBanco.Usuarios.Add(usuario);
                }
            }

            TpEmpresa novaEmpresa = ResolverEmpresaOpcional(dto.Empresa, dto.EmpresaId) ?? empresaAtual;
            bool novoAtivo = dto.Ativo ?? ativoAtual;

            projetoBanco.Nome = dto.Nome.Trim();
            projetoBanco.UrlAlvo ??= string.Empty;

            _projetoRepository.Atualizar(projetoBanco);
            _projetoRepository.SalvarMetadadosProjeto(projetoBanco.Id, novaEmpresa, novoAtivo);

            return ProjetoParaDTO.ConverterParaDto(projetoBanco, novaEmpresa, novoAtivo);
        }

        public LerProjetosDTO AlterarStatus(int id, bool ativo)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            var (empresa, _) = _projetoRepository.ObterMetadadosProjeto(projetoBanco);
            _projetoRepository.SalvarMetadadosProjeto(projetoBanco.Id, empresa, ativo);
            return ProjetoParaDTO.ConverterParaDto(projetoBanco, empresa, ativo);
        }

        public LerProjetosDTO DefinirUsuarios(int id, List<Guid>? usuariosIds)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            var (empresa, ativo) = _projetoRepository.ObterMetadadosProjeto(projetoBanco);
            List<TbUsuario> usuariosVinculados = ValidarEObterUsuarios(usuariosIds);

            projetoBanco.Usuarios.Clear();
            foreach (var usuario in usuariosVinculados)
            {
                projetoBanco.Usuarios.Add(usuario);
            }

            _projetoRepository.Atualizar(projetoBanco);
            return ProjetoParaDTO.ConverterParaDto(projetoBanco, empresa, ativo);
        }

        public LerProjetosDTO AdicionarUsuario(int id, Guid usuarioId)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            var (empresa, ativo) = _projetoRepository.ObterMetadadosProjeto(projetoBanco);
            var usuario = ValidarEObterUsuarios(new List<Guid> { usuarioId }).First();

            if (!projetoBanco.Usuarios.Any(u => u.Id == usuario.Id))
            {
                projetoBanco.Usuarios.Add(usuario);
                _projetoRepository.Atualizar(projetoBanco);
            }

            return ProjetoParaDTO.ConverterParaDto(projetoBanco, empresa, ativo);
        }

        public LerProjetosDTO RemoverUsuario(int id, Guid usuarioId)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            var (empresa, ativo) = _projetoRepository.ObterMetadadosProjeto(projetoBanco);
            var existente = projetoBanco.Usuarios.FirstOrDefault(u => u.Id == usuarioId);

            if (existente != null)
            {
                projetoBanco.Usuarios.Remove(existente);
                _projetoRepository.Atualizar(projetoBanco);
            }

            return ProjetoParaDTO.ConverterParaDto(projetoBanco, empresa, ativo);
        }

        public void Remover(int id)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            _projetoRepository.Remover(projetoBanco);
        }

        private TbProjeto ObterProjetoOuFalhar(int id)
        {
            return _projetoRepository.ObterPorId(id)
                ?? throw new KeyNotFoundException($"Projeto com ID {id} não foi encontrado.");
        }

        private void ValidarNome(string nome, int? idProjetoAtual)
        {
            if (string.IsNullOrWhiteSpace(nome) || nome.Trim().Length < 2 || nome.Trim().Length > 150)
            {
                throw new DomainException("O nome do projeto deve ter entre 2 e 150 caracteres.");
            }

            if (_projetoRepository.NomeExiste(nome, idProjetoAtual))
            {
                throw new DomainException($"Já existe um projeto cadastrado com o nome '{nome.Trim()}'.");
            }
        }

        private static TpEmpresa ResolverEmpresaObrigatoria(
            TpEmpresa? empresa,
            int? empresaId,
            List<TbUsuario> usuariosVinculados)
        {
            var resolvida = ResolverEmpresaOpcional(empresa, empresaId);
            if (resolvida.HasValue)
                return resolvida.Value;

            if (usuariosVinculados.Count > 0)
                return usuariosVinculados[0].Empresa;

            throw new DomainException("Selecione uma empresa válida para o projeto.");
        }

        private static TpEmpresa? ResolverEmpresaOpcional(TpEmpresa? empresa, int? empresaId)
        {
            if (empresa.HasValue)
            {
                if (!Enum.IsDefined(typeof(TpEmpresa), empresa.Value))
                    throw new DomainException("Empresa informada é inválida.");
                return empresa.Value;
            }

            if (empresaId.HasValue)
            {
                if (!Enum.IsDefined(typeof(TpEmpresa), empresaId.Value))
                    throw new DomainException($"Empresa com ID {empresaId.Value} é inválida.");
                return (TpEmpresa)empresaId.Value;
            }

            return null;
        }

        private List<TbUsuario> ValidarEObterUsuarios(List<Guid>? usuariosIds)
        {
            if (usuariosIds == null || usuariosIds.Count == 0)
            {
                return new List<TbUsuario>();
            }

            var idsDistintos = usuariosIds.Distinct().ToList();
            var usuariosEncontrados = _projetoRepository.ObterUsuariosPorIds(idsDistintos);

            if (usuariosEncontrados.Count != idsDistintos.Count)
            {
                var idsNaoEncontrados = idsDistintos.Except(usuariosEncontrados.Select(u => u.Id));
                throw new DomainException($"Os seguintes usuários não foram encontrados ou estão inativos: {string.Join(", ", idsNaoEncontrados)}");
            }

            return usuariosEncontrados;
        }
    }
}
