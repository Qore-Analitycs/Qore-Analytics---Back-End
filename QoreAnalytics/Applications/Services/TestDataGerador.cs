using System.Text;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Gerador determinístico/único de massa sintética e calendário dinâmico para preenchimento autônomo em testes E2E.
    /// </summary>
    public static class TestDataGerador
    {
        public static string GerarBlocoPrompt(int execucaoId, string? caminhoImagemFixaBot = null)
        {
            var sufixo = $"{Math.Abs(execucaoId % 1000):D3}{DateTime.UtcNow:HHmmss}";
            var cpf = GerarCpfValido(execucaoId + DateTime.UtcNow.Second * 37);
            var hoje = DateTime.Now.Date;
            var ontem = hoje.AddDays(-1);
            var amanha = hoje.AddDays(1);
            var proximaSemana = hoje.AddDays(7);

            var sb = new StringBuilder();
            sb.AppendLine("MASSA SINTÉTICA E CALENDÁRIO (use apenas quando o passo pedir cadastro/preenchimento sem credencial fixa):");
            sb.AppendLine($"- Nome completo: Lucas Ferreira {sufixo} | Primeiro nome: Lucas | Sobrenome: Ferreira");
            sb.AppendLine($"- E-mail único: qa.teste.{sufixo}@qoreanalytics.com.br | Senha padrão: Qore@2026!");
            sb.AppendLine($"- CPF válido: {cpf} | Telefone: (11) 98765-4321 | Data nascimento: 1996-05-15 (15/05/1996)");
            sb.AppendLine($"- Datas calculadas: Ontem={ontem:yyyy-MM-dd} ({ontem:dd/MM/yyyy}) | Hoje={hoje:yyyy-MM-dd} ({hoje:dd/MM/yyyy}) | Amanhã={amanha:yyyy-MM-dd} ({amanha:dd/MM/yyyy}) | Próxima semana={proximaSemana:yyyy-MM-dd} ({proximaSemana:dd/MM/yyyy})");
            if (!string.IsNullOrWhiteSpace(caminhoImagemFixaBot))
            {
                sb.AppendLine($"- IMAGEM FIXA DO BOT PARA TODOS OS UPLOADS (\"Eu estou testando\"): {caminhoImagemFixaBot}");
            }
            return sb.ToString();
        }

        public static string GerarCpfValido(int semente)
        {
            var rng = new Random(semente);
            var d = new int[11];
            for (var i = 0; i < 9; i++)
            {
                d[i] = rng.Next(0, 10);
            }

            if (d.Take(9).Distinct().Count() == 1)
            {
                d[8] = (d[0] + 1) % 10;
            }

            var soma1 = 0;
            for (var i = 0; i < 9; i++) soma1 += d[i] * (10 - i);
            var resto1 = soma1 % 11;
            d[9] = resto1 < 2 ? 0 : 11 - resto1;

            var soma2 = 0;
            for (var i = 0; i < 10; i++) soma2 += d[i] * (11 - i);
            var resto2 = soma2 % 11;
            d[10] = resto2 < 2 ? 0 : 11 - resto2;

            return string.Concat(d.Select(x => x.ToString()));
        }
    }
}
