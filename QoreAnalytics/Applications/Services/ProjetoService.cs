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
        private readonly IEmpresaRepository _empresaRepository;

        public ProjetoService(
            IProjetoRepository projetoRepository,
            IEmpresaRepository empresaRepository)
        {
            _projetoRepository = projetoRepository;
            _empresaRepository = empresaRepository;
        }

        public List<LerProjetosDTO> Listar(
            string? nome = null,
            string? empresa = null,
            int? empresaId = null,
            bool? status = null)
        {
            List<TbProjeto> listaBanco = _projetoRepository.Listar();
            var metadados = _projetoRepository.ObterMetadadosProjetos(listaBanco);
            var empresasPorId = _empresaRepository.Listar().ToDictionary(e => e.Id);

            var projetos = listaBanco.Select(p =>
            {
                var (empId, empNomeMeta, ativo) = metadados.TryGetValue(p.Id, out var m)
                    ? m
                    : ((int)Enums.TpEmpresa.ALFA_SOLUCOES, null, true);

                var empNome = empresasPorId.TryGetValue(empId, out var empReg)
                    ? empReg.Nome
                    : empNomeMeta;

                return ProjetoParaDTO.ConverterParaDto(p, empId, empNome, ativo);
            });

            if (!string.IsNullOrWhiteSpace(nome))
            {
                var termo = nome.Trim();
                projetos = projetos.Where(p => p.Nome.Contains(termo, StringComparison.OrdinalIgnoreCase));
            }

            if (empresaId.HasValue && empresaId.Value > 0)
            {
                projetos = projetos.Where(p => p.EmpresaId == empresaId.Value);
            }
            else if (!string.IsNullOrWhiteSpace(empresa))
            {
                var empFiltro = _empresaRepository.ObterPorReferencia(empresa);
                if (empFiltro != null)
                {
                    projetos = projetos.Where(p => p.EmpresaId == empFiltro.Id);
                }
                else
                {
                    var termoEmp = empresa.Trim();
                    projetos = projetos.Where(p => p.Empresa.Contains(termoEmp, StringComparison.OrdinalIgnoreCase));
                }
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
            return ConverterProjetoComEmpresa(projeto);
        }

        public LerProjetosDTO Adicionar(CriarProjetoDTO dto)
        {
            ValidarNome(dto.Nome, null);
            List<TbUsuario> usuariosVinculados = ValidarEObterUsuarios(dto.UsuariosIds, null);
            EmpresaRegistro empresa = ResolverEmpresaObrigatoria(dto.Empresa, dto.EmpresaId);

            var urlAlvoLimpa = !string.IsNullOrWhiteSpace(dto.UrlAlvo) &&
                               !dto.UrlAlvo.Trim().Equals("string", StringComparison.OrdinalIgnoreCase)
                ? dto.UrlAlvo.Trim()
                : string.Empty;

            TbProjeto novoProjeto = new TbProjeto
            {
                Nome = dto.Nome.Trim(),
                CriadoEm = DateTime.UtcNow,
                UrlAlvo = urlAlvoLimpa,
                UrlSwagger = null,
                EmpresaId = empresa.Id,
                Ativo = true,
                Usuarios = usuariosVinculados
            };

            _projetoRepository.Adicionar(novoProjeto);

            return ProjetoParaDTO.ConverterParaDto(novoProjeto, empresa.Id, empresa.Nome, ativo: true);
        }

        public LerProjetosDTO Atualizar(int id, AtualizarProjetoDTO dto)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            ValidarNome(dto.Nome, id);

            var metaAtual = _projetoRepository.ObterMetadadosProjeto(projetoBanco);

            if (dto.UsuariosIds != null)
            {
                List<TbUsuario> usuariosVinculados = ValidarEObterUsuarios(dto.UsuariosIds, id);
                projetoBanco.Usuarios.Clear();
                foreach (var usuario in usuariosVinculados)
                {
                    projetoBanco.Usuarios.Add(usuario);
                }
            }

            EmpresaRegistro? empresaInformada = ResolverEmpresaOpcional(dto.Empresa, dto.EmpresaId);
            int novaEmpresaId = empresaInformada?.Id ?? metaAtual.EmpresaId;
            string novaEmpresaNome = empresaInformada?.Nome
                ?? _empresaRepository.ObterPorId(metaAtual.EmpresaId)?.Nome
                ?? metaAtual.EmpresaNome
                ?? Enums.TpEmpresa.ALFA_SOLUCOES.NomeExibicao();
            bool novoAtivo = dto.Ativo ?? metaAtual.Ativo;

            projetoBanco.Nome = dto.Nome.Trim();
            if (!string.IsNullOrWhiteSpace(dto.UrlAlvo) &&
                !dto.UrlAlvo.Trim().Equals("string", StringComparison.OrdinalIgnoreCase))
            {
                projetoBanco.UrlAlvo = dto.UrlAlvo.Trim();
            }
            else
            {
                projetoBanco.UrlAlvo ??= string.Empty;
            }
            projetoBanco.EmpresaId = novaEmpresaId;
            projetoBanco.Ativo = novoAtivo;

            _projetoRepository.Atualizar(projetoBanco);

            return ProjetoParaDTO.ConverterParaDto(projetoBanco, novaEmpresaId, novaEmpresaNome, novoAtivo);
        }

        public LerProjetosDTO AlterarStatus(int id, bool ativo)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            var meta = _projetoRepository.ObterMetadadosProjeto(projetoBanco);
            var empNome = _empresaRepository.ObterPorId(meta.EmpresaId)?.Nome
                ?? meta.EmpresaNome
                ?? Enums.TpEmpresa.ALFA_SOLUCOES.NomeExibicao();

            _projetoRepository.SalvarMetadadosProjeto(projetoBanco.Id, meta.EmpresaId, empNome, ativo);
            return ProjetoParaDTO.ConverterParaDto(projetoBanco, meta.EmpresaId, empNome, ativo);
        }

        public LerProjetosDTO DefinirUsuarios(int id, List<Guid>? usuariosIds)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            List<TbUsuario> usuariosVinculados = ValidarEObterUsuarios(usuariosIds, id);

            projetoBanco.Usuarios.Clear();
            foreach (var usuario in usuariosVinculados)
            {
                projetoBanco.Usuarios.Add(usuario);
            }

            _projetoRepository.Atualizar(projetoBanco);
            return ConverterProjetoComEmpresa(projetoBanco);
        }

        public LerProjetosDTO AdicionarUsuario(int id, Guid usuarioId)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            var usuario = ValidarEObterUsuarios(new List<Guid> { usuarioId }, id).First();

            if (!projetoBanco.Usuarios.Any(u => u.Id == usuario.Id))
            {
                projetoBanco.Usuarios.Add(usuario);
                _projetoRepository.Atualizar(projetoBanco);
            }

            return ConverterProjetoComEmpresa(projetoBanco);
        }

        public LerProjetosDTO RemoverUsuario(int id, Guid usuarioId)
        {
            TbProjeto projetoBanco = ObterProjetoOuFalhar(id);
            var existente = projetoBanco.Usuarios.FirstOrDefault(u => u.Id == usuarioId);

            if (existente != null)
            {
                projetoBanco.Usuarios.Remove(existente);
                _projetoRepository.Atualizar(projetoBanco);
            }

            return ConverterProjetoComEmpresa(projetoBanco);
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

        private LerProjetosDTO ConverterProjetoComEmpresa(TbProjeto projeto)
        {
            var meta = _projetoRepository.ObterMetadadosProjeto(projeto);
            var nomeEmpresa = _empresaRepository.ObterPorId(meta.EmpresaId)?.Nome ?? meta.EmpresaNome;
            return ProjetoParaDTO.ConverterParaDto(projeto, meta.EmpresaId, nomeEmpresa, meta.Ativo);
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

        private EmpresaRegistro ResolverEmpresaObrigatoria(string? empresa, int? empresaId)
        {
            var resolvida = ResolverEmpresaOpcional(empresa, empresaId);
            if (resolvida != null)
                return resolvida;

            throw new DomainException("Todo projeto deve estar atribuído a uma empresa válida. Informe 'empresaId' ou 'empresa'.");
        }

        private EmpresaRegistro? ResolverEmpresaOpcional(string? empresa, int? empresaId)
        {
            if (empresaId.HasValue && empresaId.Value > 0)
            {
                return _empresaRepository.ObterPorId(empresaId.Value)
                    ?? throw new DomainException($"Empresa com ID {empresaId.Value} não foi encontrada.");
            }

            if (!string.IsNullOrWhiteSpace(empresa))
            {
                return _empresaRepository.ObterPorReferencia(empresa)
                    ?? throw new DomainException($"Empresa '{empresa.Trim()}' não foi encontrada.");
            }

            return null;
        }

        private List<TbUsuario> ValidarEObterUsuarios(List<Guid>? usuariosIds, int? projetoIdAtual = null)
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

            var vinculosExistentes = _projetoRepository.ObterVinculosDeUsuarios(idsDistintos);
            var conflito = vinculosExistentes.FirstOrDefault(v => !projetoIdAtual.HasValue || v.ProjetoId != projetoIdAtual.Value);
            if (conflito != null)
            {
                var nomeUsuario = conflito.Usuario?.Nome ?? conflito.UsuarioId.ToString();
                var nomeProjeto = conflito.Projeto?.Nome ?? $"#{conflito.ProjetoId}";
                throw new DomainException($"O usuário '{nomeUsuario}' já está vinculado ao projeto '{nomeProjeto}'. Um usuário só pode pertencer a um único projeto.");
            }

            return usuariosEncontrados;
        }
    }
}
