using QoreAnalytics.Applications.Conversoes;
using QoreAnalytics.DTOs.ProjetoDTO;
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

        public List<LerProjetosDTO> Listar()
        {
            List<TbProjeto> listaBanco = _projetoRepository.Listar();
            return listaBanco.Select(ProjetoParaDTO.ConverterParaDto).ToList();
        }

        public LerProjetosDTO ObterPorId(int id)
        {
            TbProjeto? projeto = _projetoRepository.ObterPorId(id);
            if (projeto == null)
            {
                throw new KeyNotFoundException($"Projeto com ID {id} não foi encontrado.");
            }

            return ProjetoParaDTO.ConverterParaDto(projeto);
        }

        public LerProjetosDTO Adicionar(CriarProjetoDTO dto)
        {
            ValidarDadosBasicos(dto.Nome, dto.UrlAlvo, dto.UrlSwagger, null);
            List<TbUsuario> usuariosVinculados = ValidarEObterUsuarios(dto.UsuariosIds);

            TbProjeto novoProjeto = new TbProjeto
            {
                Nome = dto.Nome.Trim(),
                CriadoEm = DateTime.UtcNow,
                UrlAlvo = dto.UrlAlvo.Trim(),
                UrlSwagger = string.IsNullOrWhiteSpace(dto.UrlSwagger) ? null : dto.UrlSwagger.Trim(),
                Usuarios = usuariosVinculados
            };

            _projetoRepository.Adicionar(novoProjeto);

            return ProjetoParaDTO.ConverterParaDto(novoProjeto);
        }

        public LerProjetosDTO Atualizar(int id, AtualizarProjetoDTO dto)
        {
            TbProjeto? projetoBanco = _projetoRepository.ObterPorId(id);
            if (projetoBanco == null)
            {
                throw new KeyNotFoundException($"Projeto com ID {id} não foi encontrado.");
            }

            ValidarDadosBasicos(dto.Nome, dto.UrlAlvo, dto.UrlSwagger, id);
            List<TbUsuario> usuariosVinculados = ValidarEObterUsuarios(dto.UsuariosIds);

            projetoBanco.Nome = dto.Nome.Trim();
            projetoBanco.UrlAlvo = dto.UrlAlvo.Trim();
            projetoBanco.UrlSwagger = string.IsNullOrWhiteSpace(dto.UrlSwagger) ? null : dto.UrlSwagger.Trim();

            // Atualiza os usuários associados (relacionamento N:N)
            projetoBanco.Usuarios.Clear();
            foreach (var usuario in usuariosVinculados)
            {
                projetoBanco.Usuarios.Add(usuario);
            }

            _projetoRepository.Atualizar(projetoBanco);

            return ProjetoParaDTO.ConverterParaDto(projetoBanco);
        }

        public void Remover(int id)
        {
            TbProjeto? projetoBanco = _projetoRepository.ObterPorId(id);
            if (projetoBanco == null)
            {
                throw new KeyNotFoundException($"Projeto com ID {id} não foi encontrado.");
            }

            _projetoRepository.Remover(projetoBanco);
        }

        #region Métodos Privados de Validação

        private void ValidarDadosBasicos(string nome, string urlAlvo, string? urlSwagger, int? idProjetoAtual)
        {
            if (string.IsNullOrWhiteSpace(nome) || nome.Trim().Length < 2 || nome.Trim().Length > 150)
            {
                throw new DomainException("O nome do projeto deve ter entre 2 e 150 caracteres.");
            }

            if (_projetoRepository.NomeExiste(nome, idProjetoAtual))
            {
                throw new DomainException($"Já existe um projeto cadastrado com o nome '{nome.Trim()}'.");
            }

            if (!ValidarUrl(urlAlvo))
            {
                throw new DomainException("A URL Alvo informada não é válida. Exemplo: https://meuapp.com");
            }

            if (urlAlvo.Trim().Length > 300)
            {
                throw new DomainException("A URL Alvo não pode exceder 300 caracteres.");
            }

            if (!string.IsNullOrWhiteSpace(urlSwagger))
            {
                if (!ValidarUrl(urlSwagger))
                {
                    throw new DomainException("A URL Swagger informada não é válida. Exemplo: https://meuapp.com/swagger");
                }

                if (urlSwagger.Trim().Length > 300)
                {
                    throw new DomainException("A URL Swagger não pode exceder 300 caracteres.");
                }
            }
        }

        private List<TbUsuario> ValidarEObterUsuarios(List<Guid>? usuariosIds)
        {
            if (usuariosIds == null || !usuariosIds.Any())
            {
                throw new DomainException("O projeto deve estar vinculado a pelo menos um usuário.");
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

        private static bool ValidarUrl(string url)
        {
            return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uriResult)
                   && (uriResult.Scheme == Uri.UriSchemeHttp || uriResult.Scheme == Uri.UriSchemeHttps);
        }

        #endregion
    }
}
