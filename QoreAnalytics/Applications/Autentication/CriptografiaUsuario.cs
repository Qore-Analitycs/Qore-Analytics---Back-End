using System;
using System.Security.Cryptography;
using System.Text;

namespace QoreAnalytics.Applications.Autenticacao
{
    public class CriptografiaUsuario
    {
        private const int BcryptWorkFactor = 11;

        public static byte[] CriptografarSenha(string senha)
        {
            if (string.IsNullOrEmpty(senha))
            {
                throw new ArgumentException("A senha não pode ser vazia.", nameof(senha));
            }

            var hashBcrypt = BCrypt.Net.BCrypt.HashPassword(senha, workFactor: BcryptWorkFactor);
            return Encoding.UTF8.GetBytes(hashBcrypt);
        }

        public static bool EhHashBCrypt(byte[]? hashBanco) =>
            hashBanco is { Length: >= 59 } &&
            hashBanco[0] == (byte)'$' &&
            hashBanco[1] == (byte)'2';

        public static bool VerificarSenha(string? senhaDigitada, byte[]? hashBanco)
        {
            if (string.IsNullOrEmpty(senhaDigitada) || hashBanco is null or { Length: 0 })
            {
                return false;
            }

            if (EhHashBCrypt(hashBanco))
            {
                try
                {
                    var hashTexto = Encoding.UTF8.GetString(hashBanco);
                    return BCrypt.Net.BCrypt.Verify(senhaDigitada, hashTexto);
                }
                catch
                {
                    return false;
                }
            }

            // Compatibilidade retroativa em tempo constante com hashes SHA-256 legados (32 bytes)
            if (hashBanco.Length == 32)
            {
                var bytesSenha = Encoding.UTF8.GetBytes(senhaDigitada);
                var shaDigitado = SHA256.HashData(bytesSenha);
                return CryptographicOperations.FixedTimeEquals(shaDigitado, hashBanco);
            }

            return false;
        }
    }
}