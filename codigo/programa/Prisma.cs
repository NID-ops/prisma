using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("Prisma")]
[assembly: AssemblyProduct("Prisma")]
[assembly: AssemblyDescription("Finanças pessoais")]
[assembly: AssemblyVersion("1.6.0.0")]
[assembly: AssemblyFileVersion("1.6.0.0")]

// Janela do Prisma: mostra as telas (pasta "telas") e guarda os dados em um arquivo no PC.
class Janela : Form
{
    const string Endereco = "https://prisma.example/";
    readonly string arquivo, pastaWeb, planilha;
    readonly System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer();
    readonly object trava = new object();
    Atualizacao.Nova nova; // versão nova já encontrada
    public bool Reabrir; // atualizou: abre de novo depois de fechar
    string pendente; // o que falta gravar na planilha
    string inicio; // script que entrega os dados para as telas
    bool falhou; // a última gravação não deu certo
    readonly WebView2 web = new WebView2();

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);

    public Janela(string dados, string pastaWeb, string planilha)
    {
        this.pastaWeb = pastaWeb;
        this.planilha = planilha;
        relogio.Tick += async (s, a) =>
        {
            relogio.Stop();
            Exception x = await System.Threading.Tasks.Task.Run(() => Exportar());
            if (IsDisposed || x == null) return;
            // planilha aberta no Excel: tenta de novo daqui a pouco
            if (x is IOException) { relogio.Interval = 15000; relogio.Start(); }
            else AvisoPlanilha(x);
        };
        FormClosing += (s, a) => { relogio.Stop(); Exportar(); };
        arquivo = Path.Combine(dados, "dados.json");
        Text = "Prisma";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = Color.FromArgb(10, 12, 18);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1200, 800);
        MinimumSize = new Size(400, 600);
        web.Dock = DockStyle.Fill;
        web.DefaultBackgroundColor = BackColor;
        Controls.Add(web);
        Load += Abrir;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int sim = 1;
        DwmSetWindowAttribute(Handle, 20, ref sim, 4); // barra de título escura
    }

    async void Abrir(object sender, EventArgs e)
    {
        try
        {
            var amb = await CoreWebView2Environment.CreateAsync(null, pastaWeb);
            await web.EnsureCoreWebView2Async(amb);
            var c = web.CoreWebView2;
            c.Settings.AreDevToolsEnabled = false;
            c.Settings.AreDefaultContextMenusEnabled = false;
            c.Settings.IsStatusBarEnabled = false;
            c.Settings.IsGeneralAutofillEnabled = false;
            c.Settings.IsPasswordAutosaveEnabled = false;
            c.Settings.AreBrowserAcceleratorKeysEnabled = false;
            c.SetVirtualHostNameToFolderMapping("prisma.example",
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "telas"), CoreWebView2HostResourceAccessKind.DenyCors);
            // só as telas do próprio programa podem abrir aqui
            c.NavigationStarting += (s, a) => { if (!a.Uri.StartsWith(Endereco, StringComparison.OrdinalIgnoreCase)) a.Cancel = true; };
            c.NewWindowRequested += (s, a) => { a.Handled = true; };
            c.WebMessageReceived += Receber;

            await Carregar();
        }
        catch (Exception x)
        {
            MessageBox.Show(this, "O Prisma não conseguiu abrir.\n\n" + x.Message, "Prisma", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }

    // abre as telas com o que está gravado agora
    async System.Threading.Tasks.Task Carregar()
    {
        var c = web.CoreWebView2;
        string guardado = File.Exists(arquivo) ? File.ReadAllText(arquivo, Encoding.UTF8) : null;
        if (inicio != null) c.RemoveScriptToExecuteOnDocumentCreated(inicio);
        inicio = await c.AddScriptToExecuteOnDocumentCreatedAsync(
            "window.PRISMA={dados:" + new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(guardado) + ",nuvem:" + new JavaScriptSerializer().Serialize(LerNuvem()) + ",base:" + new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(File.Exists(Ao("nuvem-base.json")) ? File.ReadAllText(Ao("nuvem-base.json"), Encoding.UTF8) : null) + ",versao:\"" + Atualizacao.Numero + "\"};");
        c.Navigate(Endereco + "index.html");
    }

    string Ao(string nome) { return Path.Combine(Path.GetDirectoryName(arquivo), nome); }

    // o acesso à nuvem fica protegido pelo Windows: só este usuário, neste PC, consegue abrir
    string LerNuvem()
    {
        try { return File.Exists(Ao("nuvem.bin")) ? Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Ao("nuvem.bin")), null, DataProtectionScope.CurrentUser)) : null; }
        catch (Exception) { return null; }
    }

    void GravarNuvem(string texto)
    {
        if (texto == "") File.Delete(Ao("nuvem.bin"));
        else File.WriteAllBytes(Ao("nuvem.bin"), ProtectedData.Protect(Encoding.UTF8.GetBytes(texto), null, DataProtectionScope.CurrentUser));
    }

    async void NovoDia()
    {
        if (falhou) return; // o que está na tela ainda não foi gravado: não recarrega
        try { await Carregar(); } catch (Exception) { } // fica como está até abrir de novo
    }

    void Receber(object sender, CoreWebView2WebMessageReceivedEventArgs a)
    {
        if (!a.Source.StartsWith(Endereco, StringComparison.OrdinalIgnoreCase)) return;
        string m = a.TryGetWebMessageAsString();
        if (m == "procurar") { ProcurarNova(); return; }
        if (m == "atualizar") { Atualizar(); return; }
        if (m == "novo-dia") { NovoDia(); return; }
        try
        {
            if (m == "ilegivel")
            {
                // o arquivo não abriu: separa uma cópia antes que algo novo seja gravado
                string copia = Path.Combine(Path.GetDirectoryName(arquivo), "dados-com-erro-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
                File.Copy(arquivo, copia, true);
                MessageBox.Show(this, "Não consegui ler seus dados, então abri o exemplo. O arquivo antigo foi separado em:\n\n" + copia,
                    "Prisma", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else if (m.StartsWith("guardar:")) { falhou = true; Guardar(m.Substring(8)); falhou = false; }
            else if (m.StartsWith("planilha:"))
            {
                lock (trava) pendente = m.Substring(9);
                relogio.Stop(); relogio.Interval = 1500; relogio.Start();
            }
            else if (m.StartsWith("nuvem:")) GravarNuvem(m.Substring(6));
            else if (m == "base:") File.Delete(Ao("nuvem-base.json"));
            else if (m.StartsWith("base:"))
            {
                File.WriteAllText(Ao("nuvem-base.novo"), m.Substring(5), new UTF8Encoding(false));
                File.Delete(Ao("nuvem-base.json"));
                File.Move(Ao("nuvem-base.novo"), Ao("nuvem-base.json"));
            }
            else if (m == "antes-da-nuvem") { if (File.Exists(arquivo)) File.Copy(arquivo, Ao("antes-da-nuvem-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json"), true); }
            else if (m == "abrir-planilha") AbrirPlanilha();
            else if (m == "mostrar-planilha") MostrarPlanilha();
        }
        catch (Exception x)
        {
            MessageBox.Show(this, "Não consegui salvar seus dados.\n\n" + x.Message, "Prisma", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    void Avisar(object o)
    {
        if (!IsDisposed && web.CoreWebView2 != null) web.CoreWebView2.PostWebMessageAsString(new JavaScriptSerializer().Serialize(o));
    }

    async void ProcurarNova()
    {
        try
        {
            nova = await System.Threading.Tasks.Task.Run(() => Atualizacao.Procurar());
            if (nova == null) Avisar(new { igual = true });
            else Avisar(new { nova = new { nova.versao, nova.notas } });
        }
        catch (Exception) { Avisar(new { erro = "Não consegui procurar atualização. Veja a internet e tente de novo." }); }
    }

    async void Atualizar()
    {
        if (nova == null) return;
        try
        {
            if (File.Exists(arquivo)) File.Copy(arquivo, Path.Combine(Path.GetDirectoryName(arquivo), "antes-da-atualizacao.json"), true);
            // o aviso na tela pode ser antigo: confere de novo qual é a última versão
            var n = nova = await System.Threading.Tasks.Task.Run(() => Atualizacao.Procurar());
            if (n == null) throw new InvalidOperationException("Você já está na última versão.");
            await System.Threading.Tasks.Task.Run(() => Atualizacao.Instalar(n, AppDomain.CurrentDomain.BaseDirectory));
            Reabrir = true;
            Close();
        }
        catch (Exception x) { Avisar(new { erro = "Não consegui atualizar. " + x.Message, instalando = true }); }
    }

    // Regrava a planilha inteira com o que está no Prisma. Devolve o erro, se houver.
    Exception Exportar()
    {
        lock (trava)
        {
            if (pendente == null) return null;
            try
            {
                byte[] b = Planilha.Gerar(pendente, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "modelo.zip"));
                Directory.CreateDirectory(Path.GetDirectoryName(planilha));
                File.WriteAllBytes(planilha, b);
                pendente = null;
                return null;
            }
            catch (Exception x) { return x; }
        }
    }

    void AvisoPlanilha(Exception x)
    {
        MessageBox.Show(this, "Seus dados estão salvos no Prisma, mas não consegui atualizar a planilha.\n\n" + x.Message, "Prisma", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    // abre a pasta com a planilha já selecionada, para guardar uma cópia
    void MostrarPlanilha()
    {
        Exception x = Exportar();
        if (x != null && !(x is IOException)) AvisoPlanilha(x);
        else if (File.Exists(planilha)) System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + planilha + "\"");
    }

    void AbrirPlanilha()
    {
        Exception x = Exportar();
        if (x is IOException && File.Exists(planilha))
            MessageBox.Show(this, "A planilha já está aberta. Feche ela no Excel e clique de novo para ver os lançamentos mais novos.", "Prisma", MessageBoxButtons.OK, MessageBoxIcon.Information);
        else if (x != null) AvisoPlanilha(x);
        else if (File.Exists(planilha))
            try { System.Diagnostics.Process.Start(planilha); }
            catch (Exception) { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + planilha + "\""); }
    }

    // Grava em um arquivo novo e só então troca, para uma queda de energia não estragar os dados.
    // A versão anterior fica em dados.bak.
    void Guardar(string texto)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(arquivo));
        string novo = arquivo + ".novo";
        using (var f = new FileStream(novo, FileMode.Create, FileAccess.Write))
        {
            byte[] b = new UTF8Encoding(false).GetBytes(texto);
            f.Write(b, 0, b.Length);
            f.Flush(true);
        }
        if (File.Exists(arquivo)) File.Replace(novo, arquivo, Path.ChangeExtension(arquivo, ".bak"));
        else File.Move(novo, arquivo);
    }
}

static class Programa
{
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int n);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);

    [STAThread]
    static void Main(string[] args)
    {
        string dados = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Prisma");
        string web = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Prisma", "janela");
        string planilha = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Prisma", "Contas - Prisma.xlsx");
        string nome = "Prisma-unico";
        // --dados <pasta>: usa outra pasta, para testar sem mexer nos dados de verdade
        // --fonte <endereço>: só junto com --dados, para testar a atualização sem o GitHub
        bool atualizado = args.Length > 0 && args[args.Length - 1] == "--atualizado";
        if (atualizado) Array.Resize(ref args, args.Length - 1);
        if (args.Length == 4 && args[0] == "--dados" && args[2] == "--fonte") Atualizacao.Fonte = args[3];
        if ((args.Length == 2 || args.Length == 4) && args[0] == "--dados")
        {
            dados = Path.GetFullPath(args[1]);
            web = Path.Combine(dados, "janela");
            planilha = Path.Combine(dados, "Contas - Prisma.xlsx");
            nome += "-teste";
        }
        bool primeiro;
        string pasta = AppDomain.CurrentDomain.BaseDirectory;
        bool reabrir = false;
        using (var unico = new Mutex(true, nome, out primeiro))
        {
            // depois de atualizar, espera a versão anterior terminar de fechar
            if (!primeiro && atualizado) try { primeiro = unico.WaitOne(15000); } catch (AbandonedMutexException) { primeiro = true; }
            if (!primeiro)
            {
                foreach (var p in System.Diagnostics.Process.GetProcessesByName("Prisma"))
                    if (p.MainWindowHandle != IntPtr.Zero)
                    {
                        if (IsIconic(p.MainWindowHandle)) ShowWindow(p.MainWindowHandle, 9);
                        SetForegroundWindow(p.MainWindowHandle);
                    }
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Atualizacao.Limpar(pasta);
            var janela = new Janela(dados, web, planilha);
            Application.Run(janela);
            reabrir = janela.Reabrir;
            unico.ReleaseMutex();
        }
        if (reabrir)
        {
            string a = "";
            foreach (string x in args) a += "\"" + x.TrimEnd('\\') + "\" ";
            System.Diagnostics.Process.Start(Path.Combine(pasta, "Prisma.exe"), a + "--atualizado");
        }
    }
}
