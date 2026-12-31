using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// Procura versão nova no GitHub, confere o pacote e troca os arquivos do programa. Não mexe nos dados.
static class Atualizacao
{
    public static string Fonte = "https://raw.githubusercontent.com/NID-ops/prisma/main/"; // só muda nos testes
    public static readonly Version Atual = Assembly.GetExecutingAssembly().GetName().Version;
    public static string Numero { get { return Atual.ToString(3); } }

    public class Nova { public string versao, notas, arquivo, sha256; }

    static byte[] Baixar(string caminho)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        using (var w = new WebClient())
        {
            w.Headers[HttpRequestHeader.UserAgent] = "Prisma";
            w.Headers[HttpRequestHeader.CacheControl] = "no-cache";
            return w.DownloadData(new Uri(Fonte + caminho));
        }
    }

    // devolve null quando já está na última versão
    public static Nova Procurar()
    {
        var n = new JavaScriptSerializer().Deserialize<Nova>(Encoding.UTF8.GetString(Baixar("versao.json")).TrimStart('\uFEFF'));
        Version v;
        if (n == null || !Version.TryParse(n.versao ?? "", out v) || v.Build < 0 ||
            !Regex.IsMatch(n.arquivo ?? "", @"^Prisma-[0-9.]+\.zip$") || !Regex.IsMatch(n.sha256 ?? "", "^[0-9a-fA-F]{64}$"))
            throw new InvalidDataException("O aviso de versão veio com erro.");
        return new Version(v.Major, v.Minor, v.Build, 0) > Atual ? n : null;
    }

    public static void Instalar(Nova n, string pasta)
    {
        byte[] b = Baixar("pacotes/" + n.arquivo);
        using (var h = SHA256.Create())
            if (!BitConverter.ToString(h.ComputeHash(b)).Replace("-", "").Equals(n.sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("O pacote baixado não confere. Nada foi mudado.");
        string nova = Path.Combine(pasta, ".nova");
        if (Directory.Exists(nova)) Directory.Delete(nova, true);
        var feitos = new List<string>(); // destino de cada arquivo já trocado
        try
        {
            List<string> nomes = Extrair(b, nova);
            foreach (string nome in nomes)
            {
                string destino = Path.Combine(pasta, nome), velho = destino + ".velho";
                Directory.CreateDirectory(Path.GetDirectoryName(destino));
                if (File.Exists(velho)) File.Delete(velho);
                // o Windows deixa renomear um arquivo em uso, mas não deixa apagar
                if (File.Exists(destino)) File.Move(destino, velho);
                feitos.Add(destino);
                File.Move(Path.Combine(nova, nome), destino);
            }
        }
        catch
        {
            foreach (string d in feitos)
            {
                if (!File.Exists(d + ".velho")) { if (File.Exists(d)) File.Delete(d); continue; }
                if (File.Exists(d)) File.Delete(d);
                File.Move(d + ".velho", d);
            }
            throw;
        }
        finally { if (Directory.Exists(nova)) Directory.Delete(nova, true); }
    }

    public static List<string> Extrair(byte[] zip, string pasta)
    {
        var nomes = new List<string>();
        string raiz = Path.GetFullPath(pasta) + Path.DirectorySeparatorChar;
        using (var z = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
        {
            foreach (var e in z.Entries)
            {
                if (e.FullName.EndsWith("/")) continue;
                string destino = Path.GetFullPath(Path.Combine(pasta, e.FullName));
                if (!destino.StartsWith(raiz, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Pacote inválido.");
                Directory.CreateDirectory(Path.GetDirectoryName(destino));
                using (var de = e.Open()) using (var para = File.Create(destino)) de.CopyTo(para);
                nomes.Add(destino.Substring(raiz.Length));
            }
        }
        if (!nomes.Contains("Prisma.exe") || !nomes.Contains(@"telas\index.html")) throw new InvalidDataException("Pacote incompleto.");
        return nomes;
    }

    // apaga o que sobrou da versão anterior
    public static void Limpar(string pasta)
    {
        try { foreach (string f in Directory.GetFiles(pasta, "*.velho", SearchOption.AllDirectories)) File.Delete(f); }
        catch (Exception) { } // ainda em uso: fica para a próxima vez
    }
}
