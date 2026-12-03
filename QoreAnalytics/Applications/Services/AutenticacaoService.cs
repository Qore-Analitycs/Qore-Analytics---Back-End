using QoreAnalytics.Applications.Autenticacao;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.DTOs.AutenticacaoDto;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using QoreAnalytics.Repositories;

namespace QoreAnalytics.Applications.Services
{
    public class AutenticacaoService
    {
        private readonly IUserRepository _userRepository;
        private readonly GeradorTokenJwt _geradorTokenJwt;
        private readonly IAppCacheService? _cache;

        public AutenticacaoService(
            IUserRepository userRepository,
            GeradorTokenJwt geradorTokenJwt,
            IAppCacheService? cache = null)
        {
            _userRepository = userRepository;
            _geradorTokenJwt = geradorTokenJwt;
            _cache = cache;
        }

        private static bool VerificarSenha(string senhaDigitada, byte[] senhaHashBanco)
        {
            var hashDigitado = CriptografiaUsuario.CriptografarSenha(senhaDigitada);

            return hashDigitado.SequenceEqual(senhaHashBanco);
        }

        public TokenDto Login(LoginDto loginDto)
        {
            TbUsuario? usuario = _userRepository.ObterUsuarioPorEmail(loginDto.Email);

            if (usuario == null)
            {
                throw new DomainException("Usuário ou senha incorreta.");
            }

            if(!usuario.EstaAtivo)
            {
                throw new DomainException("Usuário inativo.");
            };

            if (!VerificarSenha(loginDto.Senha, usuario.HashSenha))
            {
                throw new DomainException("Usuário ou senha incorreta.");
            }

            string token = _geradorTokenJwt.GerarToken(usuario);

            return new TokenDto { Token = token };
        }

        public MeDto? ObterMe(Guid usuarioId)
        {
            if (_cache == null)
            {
                return MontarMe(usuarioId);
            }

            return _cache.GetOrCreate(
                CacheNamespaces.Usuarios,
                CacheKeyBuilder.Build("me", usuarioId),
                () => MontarMe(usuarioId),
                shouldCache: static me => me != null);
        }

        private MeDto? MontarMe(Guid usuarioId)
        {
            var usuario = _userRepository.ObterUsuarioPorId(usuarioId);
            if (usuario is null) return null;

            return new MeDto
            {
                Nome = usuario.Nome,
                Email = usuario.Email,
                Cargo = usuario.Perfil.Nome.ToString(),
                id = usuario.Id,
                pathFoto = usuario.FotoCaminho != null ? $"https://localhost:7268{usuario.FotoCaminho}" : null,
            };
        }
    }
}
