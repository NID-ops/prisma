package app.prisma.financas;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.webkit.JavascriptInterface;
import android.webkit.JsResult;
import android.webkit.RenderProcessGoneDetail;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.Toast;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.text.SimpleDateFormat;
import java.util.Arrays;
import java.util.Date;
import java.util.Locale;

import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

/** Mostra as telas do Prisma e guarda os dados no celular. Faz aqui o que o Prisma.cs faz no PC. */
public class MainActivity extends Activity {
    static final String ENDERECO = "https://prisma.example/";
    static final String BAIXAR = "https://github.com/NID-ops/prisma/releases/download/";
    WebView web;
    volatile String linkNova;

    @Override
    protected void onCreate(Bundle b) {
        super.onCreate(b);
        abrir();
    }

    void abrir() {
        web = new WebView(this);
        web.setBackgroundColor(0xFF0A0C12);
        WebSettings s = web.getSettings();
        s.setJavaScriptEnabled(true);
        s.setAllowFileAccess(false);
        s.setAllowContentAccess(false);
        s.setSupportZoom(false);
        s.setBuiltInZoomControls(false);
        s.setUseWideViewPort(true); // obedece à largura e ao zoom fixo que as telas pedem
        // respeita a letra maior do celular, até onde as telas aguentam
        s.setTextZoom(Math.min(115, Math.round(100 * getResources().getConfiguration().fontScale)));
        web.setWebViewClient(new Telas());
        web.setWebChromeClient(new Perguntas());
        web.addJavascriptInterface(new Ponte(), "PrismaAndroid");
        setContentView(web);
        web.loadUrl(ENDERECO + "index.html");
    }

    @Override
    public void onBackPressed() {
        web.evaluateJavascript("window.voltarPrisma?voltarPrisma():false", r -> { if (!"true".equals(r)) moveTaskToBack(true); });
    }

    @Override
    protected void onDestroy() {
        web.destroy();
        super.onDestroy();
    }

    /** Só abre as telas que vêm dentro do app, e só fala com o GitHub (nuvem) e com a B3 (preços). */
    class Telas extends WebViewClient {
        @Override
        public WebResourceResponse shouldInterceptRequest(WebView v, WebResourceRequest r) {
            Uri u = r.getUrl();
            if (!"https".equals(u.getScheme())) return "data".equals(u.getScheme()) || "blob".equals(u.getScheme()) ? null : vazio();
            if ("api.github.com".equals(u.getHost()) || "cotacao.b3.com.br".equals(u.getHost())) return null;
            if ("prisma.example".equals(u.getHost()) && "/index.html".equals(u.getPath()))
                try { return new WebResourceResponse("text/html", "utf-8", getAssets().open("index.html")); }
                catch (IOException x) { return vazio(); }
            return vazio();
        }

        WebResourceResponse vazio() {
            return new WebResourceResponse("text/plain", "utf-8", 404, "Nada aqui", null, new ByteArrayInputStream(new byte[0]));
        }

        @Override
        public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest r) {
            return !r.getUrl().toString().startsWith(ENDERECO);
        }

        @Override
        public boolean onRenderProcessGone(WebView v, RenderProcessGoneDetail d) {
            v.destroy();
            abrir(); // o Android fechou as telas por falta de memória: abre de novo com o que está gravado
            return true;
        }
    }

    class Perguntas extends WebChromeClient {
        @Override
        public boolean onJsConfirm(WebView v, String url, String texto, JsResult r) {
            new AlertDialog.Builder(MainActivity.this).setMessage(texto)
                    .setPositiveButton("Sim", (d, q) -> r.confirm())
                    .setNegativeButton("Não", (d, q) -> r.cancel())
                    .setOnCancelListener(d -> r.cancel()).show();
            return true;
        }
    }

    /** Recados das telas. Chegam um de cada vez, fora da linha principal. */
    class Ponte {
        @JavascriptInterface
        public String inicio() {
            JSONObject o = new JSONObject();
            try {
                File d = ao("dados.json");
                // queda no meio da troca: vale a cópia anterior
                if (!d.exists()) d = ao("dados.bak");
                o.put("dados", d.exists() ? texto(ler(d)) : JSONObject.NULL);
                o.put("base", ao("nuvem-base.json").exists() ? texto(ler(ao("nuvem-base.json"))) : JSONObject.NULL);
                String n = lerNuvem();
                o.put("nuvem", n != null ? n : JSONObject.NULL);
                o.put("versao", versao());
            } catch (Exception x) { avisoCurto("Não consegui ler seus dados: " + x.getMessage()); }
            return o.toString();
        }

        @JavascriptInterface
        public void receber(String m) {
            try {
                if (m.startsWith("guardar:")) gravar("dados.json", bytes(m.substring(8)));
                else if (m.equals("nuvem:")) ao("nuvem.bin").delete();
                else if (m.startsWith("nuvem:")) gravar("nuvem.bin", fechar(bytes(m.substring(6))));
                else if (m.equals("base:")) ao("nuvem-base.json").delete();
                else if (m.startsWith("base:")) gravar("nuvem-base.json", bytes(m.substring(5)));
                else if (m.equals("antes-da-nuvem")) separar("antes-da-nuvem-");
                else if (m.equals("ilegivel")) {
                    separar("dados-com-erro-");
                    avisoCurto("Não consegui ler seus dados. Separei uma cópia e abri o exemplo.");
                }
                else if (m.startsWith("copiar:")) copiar(m.substring(7));
                else if (m.equals("novo-dia")) runOnUiThread(() -> web.loadUrl(ENDERECO + "index.html"));
                else if (m.equals("procurar")) new Thread(MainActivity.this::procurar).start();
                else if (m.equals("atualizar")) baixar();
            } catch (Exception x) { avisoCurto("Não consegui salvar: " + x.getMessage()); }
        }
    }

    File ao(String nome) { return new File(getFilesDir(), nome); }
    static byte[] bytes(String s) { return s.getBytes(StandardCharsets.UTF_8); }
    static String texto(byte[] b) { return new String(b, StandardCharsets.UTF_8); }

    static byte[] tudo(InputStream e) throws IOException {
        try (InputStream i = e; ByteArrayOutputStream o = new ByteArrayOutputStream()) {
            byte[] b = new byte[65536];
            for (int n; (n = i.read(b)) > 0; ) o.write(b, 0, n);
            return o.toByteArray();
        }
    }

    static byte[] ler(File f) throws IOException { return tudo(new FileInputStream(f)); }

    // grava em um arquivo novo e só então troca; a versão anterior dos dados fica em dados.bak
    void gravar(String nome, byte[] b) throws IOException {
        File f = ao(nome), novo = ao(nome + ".novo");
        try (FileOutputStream o = new FileOutputStream(novo)) { o.write(b); o.getFD().sync(); }
        if (nome.equals("dados.json") && f.exists() && !f.renameTo(ao("dados.bak"))) throw new IOException("sem cópia anterior");
        if (!novo.renameTo(f)) throw new IOException("o arquivo não foi trocado");
    }

    void separar(String nome) throws IOException {
        File f = ao("dados.json");
        if (f.exists()) gravar(nome + new SimpleDateFormat("yyyyMMdd-HHmmss", Locale.US).format(new Date()) + ".json", ler(f));
    }

    // o acesso à nuvem fica embaralhado com uma chave que não sai do Android
    static SecretKey chave() throws Exception {
        KeyStore k = KeyStore.getInstance("AndroidKeyStore");
        k.load(null);
        if (k.containsAlias("prisma-nuvem")) return (SecretKey) k.getKey("prisma-nuvem", null);
        KeyGenerator g = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
        g.init(new KeyGenParameterSpec.Builder("prisma-nuvem", KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).setKeySize(256).build());
        return g.generateKey();
    }

    static byte[] fechar(byte[] b) throws Exception {
        Cipher c = Cipher.getInstance("AES/GCM/NoPadding");
        c.init(Cipher.ENCRYPT_MODE, chave());
        byte[] iv = c.getIV(), d = c.doFinal(b), r = new byte[1 + iv.length + d.length];
        r[0] = (byte) iv.length;
        System.arraycopy(iv, 0, r, 1, iv.length);
        System.arraycopy(d, 0, r, 1 + iv.length, d.length);
        return r;
    }

    String lerNuvem() {
        try {
            if (!ao("nuvem.bin").exists()) return null;
            byte[] r = ler(ao("nuvem.bin"));
            int n = r[0];
            Cipher c = Cipher.getInstance("AES/GCM/NoPadding");
            c.init(Cipher.DECRYPT_MODE, chave(), new GCMParameterSpec(128, Arrays.copyOfRange(r, 1, 1 + n)));
            return texto(c.doFinal(r, 1 + n, r.length - 1 - n));
        } catch (Exception x) { return null; } // pede para conectar de novo
    }

    void copiar(String t) {
        runOnUiThread(() -> ((ClipboardManager) getSystemService(CLIPBOARD_SERVICE)).setPrimaryClip(ClipData.newPlainText("Prisma", t)));
    }

    void avisoCurto(String t) { runOnUiThread(() -> Toast.makeText(this, t, Toast.LENGTH_LONG).show()); }

    String versao() {
        try { return getPackageManager().getPackageInfo(getPackageName(), 0).versionName; }
        catch (Exception x) { return ""; }
    }

    /* ---------- versão nova: fica nas versões publicadas do repositório ---------- */
    static boolean maior(String a, String b) {
        String[] x = a.split("\\."), y = b.split("\\.");
        for (int i = 0; i < 3; i++) {
            int p = i < x.length ? Integer.parseInt(x[i]) : 0, q = i < y.length ? Integer.parseInt(y[i]) : 0;
            if (p != q) return p > q;
        }
        return false;
    }

    void procurar() {
        try {
            HttpURLConnection c = (HttpURLConnection) new URL("https://api.github.com/repos/NID-ops/prisma/releases/latest").openConnection();
            c.setConnectTimeout(15000);
            c.setReadTimeout(15000);
            c.setRequestProperty("User-Agent", "Prisma");
            c.setRequestProperty("Accept", "application/vnd.github+json");
            JSONObject r = c.getResponseCode() == 404 ? new JSONObject() : new JSONObject(texto(tudo(c.getInputStream())));
            String v = r.optString("tag_name").replace("v", "");
            JSONArray a = r.optJSONArray("assets");
            String link = null;
            for (int i = 0; a != null && i < a.length(); i++) {
                String l = a.getJSONObject(i).optString("browser_download_url");
                if (l.startsWith(BAIXAR) && l.endsWith(".apk")) link = l;
            }
            if (link != null && maior(v, versao())) {
                linkNova = link;
                avisar(new JSONObject().put("nova", new JSONObject().put("versao", v).put("notas", r.optString("body").split("\n")[0].trim())));
            } else avisar(new JSONObject().put("igual", true));
        } catch (Exception x) {
            try { avisar(new JSONObject().put("erro", "Não consegui procurar atualização. Veja a internet e tente de novo.")); } catch (Exception y) { }
        }
    }

    void baixar() {
        if (linkNova != null) runOnUiThread(() -> startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(linkNova))));
    }

    void avisar(JSONObject o) {
        runOnUiThread(() -> web.evaluateJavascript("window.recebePrisma&&recebePrisma(" + JSONObject.quote(o.toString()) + ")", null));
    }
}
