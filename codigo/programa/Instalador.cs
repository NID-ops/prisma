using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("Instalar o Prisma")]
[assembly: AssemblyProduct("Prisma")]

// Instala o Prisma só para este usuário e cria os atalhos. Não mexe nos dados.
static class Instalador
{
    [STAThread]
    static int Main(string[] args)
    {
        // --pasta <pasta>: instala em outro lugar, sem atalhos nem janelas, para testar
        bool teste = args.Length == 2 && args[0] == "--pasta";
        string pasta = teste ? Path.GetFullPath(args[1]) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Prisma");
        string exe = Path.Combine(pasta, "Prisma.exe");
        try
        {
            if (!teste)
            {
                if (MessageBox.Show("Instalar o Prisma neste computador?", "Prisma", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return 1;
                while (Process.GetProcessesByName("Prisma").Length > 0)
                    if (MessageBox.Show("O Prisma está aberto. Feche ele e clique em OK para continuar.", "Prisma", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return 1;
            }
            var m = new MemoryStream();
            using (var r = Assembly.GetExecutingAssembly().GetManifestResourceStream("pacote.zip")) r.CopyTo(m);
            Atualizacao.Extrair(m.ToArray(), pasta);
            if (teste) return 0;
            Atalho(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), pasta, exe);
            Atalho(Environment.GetFolderPath(Environment.SpecialFolder.Programs), pasta, exe);
            Process.Start(exe);
            return 0;
        }
        catch (Exception x)
        {
            if (!teste) MessageBox.Show("Não consegui instalar o Prisma.\n\n" + x.Message, "Prisma", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 2;
        }
    }

    static void Atalho(string onde, string pasta, string exe)
    {
        // o atalho nasce sem acento e depois ganha o nome certo, porque o WScript.Shell pode trocar o acento
        string tmp = Path.Combine(onde, "Prisma-novo.lnk"), final = Path.Combine(onde, "Prisma.lnk");
        Type t = Type.GetTypeFromProgID("WScript.Shell");
        object s = Activator.CreateInstance(t), a = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, s, new object[] { tmp });
        Action<string, string> poe = (n, v) => a.GetType().InvokeMember(n, BindingFlags.SetProperty, null, a, new object[] { v });
        poe("TargetPath", exe); poe("WorkingDirectory", pasta); poe("IconLocation", Path.Combine(pasta, "icone.ico"));
        a.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, a, null);
        if (File.Exists(final)) File.Delete(final);
        File.Move(tmp, final);
    }
}
