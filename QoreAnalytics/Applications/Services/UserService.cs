using QoreAnalytics.Applications.Autenticacao;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.DTOs.AutenticacaoDto;
using QoreAnalytics.DTOs.UserDto;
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

        public List<ListarUsuarioDto> ObterUsuarios(int? pagina, string? nome, int? cargo, bool? status, int? tamanhoPagina)
        {
            List<TbUsuario> usuarios = _userRepository.ObterUsuarios(pagina ?? 1, tamanhoPagina ?? 10, nome, cargo, status);

            List<ListarUsuarioDto> usuariosDto = usuarios
                .Select(usuario => new ListarUsuarioDto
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
                Imagem = usuario.FotoCaminho != null ? $"https://localhost:7268{usuario.FotoCaminho}" : null
            }).ToList();

            return usuariosDto;
        }

        public ListarUsuarioDto ObterUsuarioPorId(Guid id)
        {
            TbUsuario? usuario = _userRepository.ObterUsuarioPorId(id);
            if (usuario == null)
            {
                throw new DomainException("Usuário não encontrado.");
            }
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
                Imagem = usuario.FotoCaminho ?? null
            };
        }

        public void CriarUsuario(CriarUsuarioDto criarUsuarioDto)
        {
            var usuarioExistente = _userRepository.ObterUsuarioPorEmail(criarUsuarioDto.Email);
            if (usuarioExistente != null)
            {
                throw new DomainException("Usuário já existe.");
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
