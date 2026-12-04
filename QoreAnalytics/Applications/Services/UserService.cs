using System;
using System.Collections.Generic;
using System.Linq;
using QoreAnalytics.Applications.Autenticacao;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.DTOs.AutenticacaoDto;
using QoreAnalytics.DTOs.PaginadoDto;
using QoreAnalytics.DTOs.PaginadoDto.UsuarioPaginadoDto;
using QoreAnalytics.DTOs.UserDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using QoreAnalytics.Repositories;
using System.Security.Cryptography;

namespace QoreAnalytics.Applications.Services
{
    public class UserService
    {
        private readonly IUserRepository _userRepository;
        private readonly ArmazenamentoImagemService _armazenamento;
        private readonly IAppCacheService? _cache;

        public UserService(
            IUserRepository userRepository,
            ArmazenamentoImagemService armazenamento,
            IAppCacheService? cache = null)
        {
            _userRepository = userRepository;
            _armazenamento = armazenamento;
            _cache = cache;
        }

        public UsuarioPaginadoDto ObterUsuarios(
            int? pagina, int? tamanhoPagina, string? nome, int? cargo, bool? status, int? projetoId)
        {
            int paginaAtual = Math.Max(pagina ?? 1, 1);
            int tamanho = Math.Clamp(tamanhoPagina ?? 10, 1, 100);

            if (_cache == null)
            {
                return CarregarUsuariosPaginados(paginaAtual, tamanho, nome, cargo, status, projetoId);
            }

            return _cache.GetOrCreate(
                CacheNamespaces.Usuarios,
                CacheKeyBuilder.Build("list", paginaAtual, tamanho, nome, cargo, status, projetoId),
                () => CarregarUsuariosPaginados(paginaAtual, tamanho, nome, cargo, status, projetoId));
        }

        public ListarUsuarioDto ObterUsuarioPorId(Guid id)
        {
            if (_cache == null)
            {
                return CarregarUsuarioPorId(id);
            }

            return _cache.GetOrCreate(
                CacheNamespaces.Usuarios,
                CacheKeyBuilder.Build("by-id", id),
                () => CarregarUsuarioPorId(id));
        }

        private UsuarioPaginadoDto CarregarUsuariosPaginados(
            int paginaAtual, int tamanho, string? nome, int? cargo, bool? status, int? projetoId)
        {
            UsuarioPaginadoDto resultado = _userRepository.ObterUsuarios(paginaAtual, tamanho, nome, cargo, status, projetoId);
            resultado.PorCargo = _userRepository.ContarPorCargo();
            return resultado;
        }

        private ListarUsuarioDto CarregarUsuarioPorId(Guid id)
        {
            TbUsuario? usuario = _userRepository.ObterUsuarioPorId(id);
            if (usuario == null)
            {
                throw new DomainException("Usuário não encontrado.");
            }

            var vinculos = usuario.TbProjetosUsuarios
                .OrderByDescending(pu => pu.AtribuidoEm)
                .ThenBy(pu => pu.ProjetoId)
                .ToList();
            var vinculo = vinculos.FirstOrDefault();

            return new ListarUsuarioDto
            {
                Id = usuario.Id,
                Nome = usuario.Nome,
                Email = usuario.Email,
                Ativo = usuario.EstaAtivo,
                Cargo = new CargoDto
                {
                    Id = usuario.Perfil.Id,
                    Nome = usuario.Perfil.Nome.ToString()
                },
                Imagem = usuario.FotoCaminho ?? null,
                ProjetoId = vinculo?.ProjetoId,
                Projeto = vinculo?.Projeto?.Nome,
                Projetos = vinculos
                    .Where(v => v.Projeto != null)
                    .Select(v => new ProjetoResumoUsuarioDto
                    {
                        Id = v.ProjetoId,
                        Nome = v.Projeto.Nome
                    })
                    .ToList()
            };
        }

        public void CriarUsuario(CriarUsuarioDto criarUsuarioDto)
        {
            if (criarUsuarioDto == null)
            {
                throw new DomainException("Informe os dados do usuário.");
            }

            var nomeLimpo = NormalizarNome(criarUsuarioDto.Nome);
            var emailNorm = NormalizarEmail(criarUsuarioDto.Email);

            if (string.IsNullOrWhiteSpace(criarUsuarioDto.Senha))
            {
                throw new DomainException("Informe uma senha válida.");
            }

            if (criarUsuarioDto.PerfilId <= 0 || _userRepository.ObterPerfilPorId(criarUsuarioDto.PerfilId) == null)
            {
                throw new DomainException("Cargo/perfil inválido.");
            }

            var usuarioExistente = _userRepository.ObterUsuarioPorEmail(emailNorm);
            if (usuarioExistente != null)
            {
                throw new DomainException("Usuário já existe.");
            }

            var projetosAtribuir = ResolverProjetosAtribuicao(
                criarUsuarioDto.ProjetoId,
                criarUsuarioDto.ProjetosIds);

            var novoUsuario = new TbUsuario
            {
                Nome = nomeLimpo,
                Email = emailNorm,
                EstaAtivo = true,
                HashSenha = CriptografiaUsuario.CriptografarSenha(criarUsuarioDto.Senha),
                PerfilId = criarUsuarioDto.PerfilId
            };

            _userRepository.CriarUsuario(novoUsuario);

            if (projetosAtribuir != null && projetosAtribuir.Count > 0)
            {
                _userRepository.DefinirProjetosUsuario(novoUsuario.Id, projetosAtribuir);
            }

            InvalidarCachesUsuario();
        }

        public void DesativarUsuario(Guid id)
        {
            TbUsuario? usuario = _userRepository.ObterUsuarioPorId(id);
            if (usuario == null)
            {
                throw new DomainException("Usuário não encontrado.");
            }
            _userRepository.DesativarUsuario(usuario.Id);
            InvalidarCachesUsuario();
        }

        public void AtivarUsuario(Guid id)
        {
            TbUsuario? usuario = _userRepository.ObterUsuarioPorId(id);

            if(usuario == null)
            {
                throw new DomainException("Usuário não encontrado.");
            }

            _userRepository.AtivarUsuario(usuario.Id);
            InvalidarCachesUsuario();
        }

        public void AlterarUsuario(AlterarUsuarioDto dto, Guid id)
        {
            if (dto == null)
            {
                throw new DomainException("Informe os dados para atualização do usuário.");
            }

            var usuario = _userRepository.ObterUsuarioPorId(id)
                ?? throw new DomainException("Usuário não encontrado.");

            if (!string.IsNullOrWhiteSpace(dto.Nome))
            {
                usuario.Nome = NormalizarNome(dto.Nome);
            }

            if (!string.IsNullOrWhiteSpace(dto.Email))
            {
                var emailNorm = NormalizarEmail(dto.Email);
                var usuarioComMesmoEmail = _userRepository.ObterUsuarioPorEmail(emailNorm);
                if (usuarioComMesmoEmail != null && usuarioComMesmoEmail.Id != id)
                {
                    throw new DomainException("Já existe outro usuário cadastrado com este e-mail.");
                }
                usuario.Email = emailNorm;
            }

            if (dto.PerfilId.HasValue)
            {
                if (dto.PerfilId.Value <= 0 || _userRepository.ObterPerfilPorId(dto.PerfilId.Value) == null)
                {
                    throw new DomainException("Cargo/perfil inválido.");
                }
                usuario.PerfilId = dto.PerfilId.Value;
            }

            var projetosAtribuir = ResolverProjetosAtribuicao(dto.ProjetoId, dto.ProjetosIds);

            if (dto.NovaSenha != null)
            {
                if (string.IsNullOrWhiteSpace(dto.NovaSenha))
                    throw new DomainException("Informe uma nova senha válida.");

                if (dto.ConfirmarNovaSenha != null && dto.NovaSenha != dto.ConfirmarNovaSenha)
                    throw new DomainException("A nova senha e a confirmação não coincidem.");

                if (!string.IsNullOrWhiteSpace(dto.SenhaAtual) &&
                    !CriptografiaUsuario.VerificarSenha(dto.SenhaAtual, usuario.HashSenha))
                    throw new DomainException("Senha atual incorreta.");

                usuario.HashSenha = CriptografiaUsuario.CriptografarSenha(dto.NovaSenha);
            }

            _userRepository.AlterarUsuario(usuario);

            if (projetosAtribuir != null)
            {
                _userRepository.DefinirProjetosUsuario(id, projetosAtribuir);
            }

            InvalidarCachesUsuario();
        }

        public ListarUsuarioDto AlterarProjetoUsuario(Guid usuarioId, int? projetoId, List<int>? projetosIds = null)
        {
            var usuario = _userRepository.ObterUsuarioPorId(usuarioId)
                ?? throw new KeyNotFoundException("Usuário não encontrado.");

            if (!projetoId.HasValue && projetosIds == null)
            {
                throw new DomainException("Informe 'projetosIds' ou 'projetoId' para atualizar os projetos do usuário.");
            }

            var projetosAtribuir = ResolverProjetosAtribuicao(projetoId, projetosIds)
                ?? new List<int>();

            _userRepository.DefinirProjetosUsuario(usuario.Id, projetosAtribuir);
            InvalidarCachesUsuario();
            return ObterUsuarioPorId(usuario.Id);
        }

        private List<int>? ResolverProjetosAtribuicao(int? projetoId, List<int>? projetosIds)
        {
            if (projetosIds == null && !projetoId.HasValue)
            {
                return null;
            }

            var ids = new List<int>();

            if (projetosIds != null)
            {
                if (projetosIds.Any(id => id <= 0))
                {
                    throw new DomainException("Informe apenas IDs de projeto válidos.");
                }

                ids.AddRange(projetosIds);
            }

            if (projetoId.HasValue)
            {
                if (projetoId.Value < 0)
                {
                    throw new DomainException("Informe um ID de projeto válido.");
                }

                if (projetoId.Value > 0)
                {
                    ids.Add(projetoId.Value);
                }
            }

            ids = ids.Distinct().ToList();

            if (ids.Count > 0)
            {
                var existentes = _userRepository.ObterProjetosExistentes(ids);
                var naoEncontrados = ids.Where(pid => !existentes.Contains(pid)).ToList();
                if (naoEncontrados.Count > 0)
                {
                    throw new DomainException($"Projeto(s) com ID {string.Join(", ", naoEncontrados)} não encontrado(s).");
                }
            }

            return ids;
        }

        private static string NormalizarNome(string? nome)
        {
            var nomeLimpo = (nome ?? string.Empty).Trim();
            if (nomeLimpo.Length < 2 || nomeLimpo.Length > 120)
            {
                throw new DomainException("O nome do usuário deve ter entre 2 e 120 caracteres.");
            }

            return nomeLimpo;
        }

        private static string NormalizarEmail(string? email)
        {
            var emailNorm = (email ?? string.Empty).Trim().ToLowerInvariant();
            var idx = emailNorm.IndexOf('@');
            if (emailNorm.Length < 5 ||
                emailNorm.Length > 150 ||
                emailNorm.Any(char.IsWhiteSpace) ||
                idx <= 0 ||
                idx != emailNorm.LastIndexOf('@') ||
                idx >= emailNorm.Length - 1)
            {
                throw new DomainException("Informe um e-mail válido (entre 5 e 150 caracteres).");
            }

            return emailNorm;
        }

        public async Task<string> AtualizarAsync(Guid usuarioId, IFormFile arquivo)
        {
            var usuario = _userRepository.ObterUsuarioPorId(usuarioId)
                ?? throw new DomainException("Usuário não encontrado.");

            var novoCaminho = await _armazenamento.SalvarFotoUsuarioAsync(usuarioId, arquivo);

            _userRepository.AlterarFoto(usuarioId, novoCaminho);
            _armazenamento.Remover(usuario.FotoCaminho);
            InvalidarCachesUsuario();

            return novoCaminho;
        }

        public void Remover(Guid usuarioId)
        {
            var usuario = _userRepository.ObterUsuarioPorId(usuarioId)
                ?? throw new DomainException("Usuário não encontrado.");

            _userRepository.AlterarFoto(usuarioId, null);
            _armazenamento.Remover(usuario.FotoCaminho);
            InvalidarCachesUsuario();
        }

        private void InvalidarCachesUsuario() =>
            _cache?.InvalidateNamespace(
                CacheNamespaces.Usuarios,
                CacheNamespaces.Projetos,
                CacheNamespaces.Empresas,
                CacheNamespaces.Planos,
                CacheNamespaces.Dashboard,
                CacheNamespaces.Execucoes,
                CacheNamespaces.Historico,
                CacheNamespaces.Relatorios,
                CacheNamespaces.Assinaturas);

    }
}
