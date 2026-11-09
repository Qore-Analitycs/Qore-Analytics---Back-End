using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.DTOs.AutenticacaoDto;
using QoreAnalytics.DTOs.UserDto;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using QoreAnalytics.Repositories;

namespace QoreAnalytics.Applications.Services
{
    public class UserService
    {
        private readonly IUserRepository _userRepository;

        public UserService(IUserRepository userRepository)
        {
            _userRepository = userRepository;
        }

        public List<ListarUsuarioDto> ObterUsuarios()
        {
            List<TbUsuario> usuarios = _userRepository.ObterUsuarios();

            List<ListarUsuarioDto> usuariosDto = usuarios.Select(usuario => new ListarUsuarioDto
            {
                Id = usuario.Id,
                Nome = usuario.Nome,
                Email = usuario.Email,
                Ativo = usuario.EstaAtivo,
                Cargo = usuario.Perfil.Nome.ToString(),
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
                Cargo = usuario.Perfil.Nome.ToString(),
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
                HashSenha = criarUsuarioDto.Senha,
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
    }
}
