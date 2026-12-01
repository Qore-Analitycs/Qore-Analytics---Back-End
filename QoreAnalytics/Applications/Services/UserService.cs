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

        public UserService(IUserRepository userRepository, ArmazenamentoImagemService armazenamento)
        {
            _userRepository = userRepository;
            _armazenamento = armazenamento;
        }

        public UsuarioPaginadoDto ObterUsuarios(
            int? pagina, int? tamanhoPagina, string? nome, int? cargo, bool? status, int? projetoId)
        {
            int paginaAtual = Math.Max(pagina ?? 1, 1);
            int tamanho = Math.Clamp(tamanhoPagina ?? 10, 1, 100);

            UsuarioPaginadoDto resultado = _userRepository.ObterUsuarios(paginaAtual, tamanho, nome, cargo, status, projetoId);

            resultado.PorCargo = _userRepository.ContarPorCargo();
            return resultado;
        }

        public ListarUsuarioDto ObterUsuarioPorId(Guid id)
        {
            TbUsuario? usuario = _userRepository.ObterUsuarioPorId(id);
            if (usuario == null)
            {
                throw new DomainException("Usuário não encontrado.");
            }

            var vinculo = usuario.TbProjetosUsuarios
                .OrderByDescending(pu => pu.AtribuidoEm)
                .FirstOrDefault();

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
                Projeto = vinculo?.Projeto?.Nome
            };
        }

        public void CriarUsuario(CriarUsuarioDto criarUsuarioDto)
        {
            var usuarioExistente = _userRepository.ObterUsuarioPorEmail(criarUsuarioDto.Email);
            if (usuarioExistente != null)
            {
                throw new DomainException("Usuário já existe.");
            }

            if (criarUsuarioDto.ProjetoId.HasValue)
            {
                if (criarUsuarioDto.ProjetoId.Value <= 0 || !_userRepository.ProjetoExiste(criarUsuarioDto.ProjetoId.Value))
                {
                    throw new DomainException($"Projeto com ID {criarUsuarioDto.ProjetoId.Value} não foi encontrado.");
                }
            }

            var novoUsuario = new TbUsuario
            {
                Nome = criarUsuarioDto.Nome,
                Email = criarUsuarioDto.Email,
                EstaAtivo = true,
                HashSenha = CriptografiaUsuario.CriptografarSenha(criarUsuarioDto.Senha),
                PerfilId = criarUsuarioDto.PerfilId
            };

            _userRepository.CriarUsuario(novoUsuario);

            if (criarUsuarioDto.ProjetoId is > 0)
            {
                _userRepository.DefinirProjetoUnico(novoUsuario.Id, criarUsuarioDto.ProjetoId.Value);
            }
        }

        public void DesativarUsuario(Guid id)
        {
            TbUsuario? usuario = _userRepository.ObterUsuarioPorId(id);
            if (usuario == null)
            {
                throw new DomainException("Usuário não encontrado.");
            }
            _userRepository.DesativarUsuario(usuario.Id);
        }

        public void AtivarUsuario(Guid id)
        {
            TbUsuario? usuario = _userRepository.ObterUsuarioPorId(id);

            if(usuario == null)
            {
                throw new DomainException("Usuário não encontrado.");
            }

            _userRepository.AtivarUsuario(usuario.Id);
        }

        public void AlterarUsuario(AlterarUsuarioDto dto, Guid id)
        {
            var usuario = _userRepository.ObterUsuarioPorId(id)
                ?? throw new DomainException("Usuário não encontrado.");

            if (!string.IsNullOrWhiteSpace(dto.Nome))
                usuario.Nome = dto.Nome;

            if (!string.IsNullOrWhiteSpace(dto.Email))
                usuario.Email = dto.Email;

            if (dto.PerfilId is > 0)
                usuario.PerfilId = dto.PerfilId.Value;

            if (dto.ProjetoId.HasValue)
            {
                if (dto.ProjetoId.Value > 0 && !_userRepository.ProjetoExiste(dto.ProjetoId.Value))
                    throw new DomainException($"Projeto com ID {dto.ProjetoId.Value} não foi encontrado.");

                if (dto.ProjetoId.Value < 0)
                    throw new DomainException("Informe um ID de projeto válido.");
            }

            if (!string.IsNullOrEmpty(dto.NovaSenha))
            {
                if (string.IsNullOrEmpty(dto.SenhaAtual))
                    throw new DomainException("Informe a senha atual para alterá-la.");

                if (dto.NovaSenha != dto.ConfirmarNovaSenha)
                    throw new DomainException("A nova senha e a confirmação não coincidem.");

                if (!CryptographicOperations.FixedTimeEquals(
                        usuario.HashSenha,
                        CriptografiaUsuario.CriptografarSenha(dto.SenhaAtual)))
                    throw new DomainException("Senha atual incorreta.");

                usuario.HashSenha = CriptografiaUsuario.CriptografarSenha(dto.NovaSenha);
            }

            _userRepository.AlterarUsuario(usuario);

            if (dto.ProjetoId.HasValue)
            {
                _userRepository.DefinirProjetoUnico(id, dto.ProjetoId.Value > 0 ? dto.ProjetoId.Value : null);
            }
        }

        public ListarUsuarioDto AlterarProjetoUsuario(Guid usuarioId, int? projetoId)
        {
            var usuario = _userRepository.ObterUsuarioPorId(usuarioId)
                ?? throw new KeyNotFoundException("Usuário não encontrado.");

            if (projetoId.HasValue && projetoId.Value != 0)
            {
                if (projetoId.Value < 0 || !_userRepository.ProjetoExiste(projetoId.Value))
                {
                    throw new DomainException($"Projeto com ID {projetoId.Value} não foi encontrado.");
                }
            }

            _userRepository.DefinirProjetoUnico(usuario.Id, projetoId is > 0 ? projetoId.Value : null);
            return ObterUsuarioPorId(usuario.Id);
        }

        public async Task<string> AtualizarAsync(Guid usuarioId, IFormFile arquivo)
        {
            var usuario = _userRepository.ObterUsuarioPorId(usuarioId)
                ?? throw new DomainException("Usuário não encontrado.");

            var novoCaminho = await _armazenamento.SalvarFotoUsuarioAsync(usuarioId, arquivo);

            _userRepository.AlterarFoto(usuarioId, novoCaminho);
            _armazenamento.Remover(usuario.FotoCaminho);

            return novoCaminho;
        }

        public void Remover(Guid usuarioId)
        {
            var usuario = _userRepository.ObterUsuarioPorId(usuarioId)
                ?? throw new DomainException("Usuário não encontrado.");

            _userRepository.AlterarFoto(usuarioId, null);
            _armazenamento.Remover(usuario.FotoCaminho);
        }

    }
}
