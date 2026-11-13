using QoreAnalytics.Exceptions;

public class ArmazenamentoImagemService
{
    private const long TamanhoMaximoBytes = 2 * 1024 * 1024;
    private readonly string _pasta;

    public ArmazenamentoImagemService(IWebHostEnvironment env)
    {
        _pasta = Path.Combine(env.ContentRootPath, "uploads", "usuarios");
        Directory.CreateDirectory(_pasta);
    }

    public async Task<string> SalvarFotoUsuarioAsync(Guid usuarioId, IFormFile arquivo)
    {
        if (arquivo is null || arquivo.Length == 0)
            throw new DomainException("Arquivo não enviado.");

        if (arquivo.Length > TamanhoMaximoBytes)
            throw new DomainException("A imagem deve ter no máximo 2 MB.");

        var cabecalho = new byte[12];
        int lidos;
        await using (var leitura = arquivo.OpenReadStream())
        {
            lidos = await leitura.ReadAsync(cabecalho);
        }
        if (lidos < 12) Array.Resize(ref cabecalho, lidos);

        var extensao = DetectarExtensao(cabecalho)
            ?? throw new DomainException("Formato inválido. Use JPG, PNG ou WEBP.");

        var nomeArquivo = $"{usuarioId}_{Guid.NewGuid():N}{extensao}";
        var caminhoFisico = Path.Combine(_pasta, nomeArquivo);

        await using (var destino = new FileStream(caminhoFisico, FileMode.Create))
        {
            await arquivo.CopyToAsync(destino);
        }

        return $"/uploads/usuarios/{nomeArquivo}";
    }

    public void Remover(string? caminhoRelativo)
    {
        if (string.IsNullOrWhiteSpace(caminhoRelativo)) return;

        var caminhoFisico = Path.Combine(_pasta, Path.GetFileName(caminhoRelativo));
        if (File.Exists(caminhoFisico)) File.Delete(caminhoFisico);
    }

    private static string? DetectarExtensao(byte[] h)
    {
        if (h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF)
            return ".jpg";

        if (h.Length >= 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47)
            return ".png";

        if (h.Length >= 12 && h[0] == 0x52 && h[1] == 0x49 && h[2] == 0x46 && h[3] == 0x46
                           && h[8] == 0x57 && h[9] == 0x45 && h[10] == 0x42 && h[11] == 0x50)
            return ".webp";

        return null;
    }
}