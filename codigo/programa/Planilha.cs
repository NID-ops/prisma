using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml;

// Gera a planilha de contas (.xlsx), uma aba por mês, com o desenho guardado em modelo.zip.
static class Planilha
{
    const string Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    const string Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    const string Cab = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>";
    const int Primeira = 9, Ultima = 100; // linhas dos lançamentos no modelo

    class Aba
    {
        public XmlDocument Doc;
        readonly Dictionary<string, XmlElement> cel = new Dictionary<string, XmlElement>();
        readonly Dictionary<int, XmlElement> lin = new Dictionary<int, XmlElement>();
        readonly XmlElement dados;

        public Aba(string modelo)
        {
            Doc = new XmlDocument();
            Doc.LoadXml(modelo);
            dados = (XmlElement)Doc.GetElementsByTagName("sheetData", Ns)[0];
            foreach (XmlElement r in dados.ChildNodes)
            {
                lin[int.Parse(r.GetAttribute("r"))] = r;
                foreach (XmlElement c in r.ChildNodes) cel[c.GetAttribute("r")] = c;
            }
        }

        XmlElement Celula(string col, int n, string estilo)
        {
            XmlElement c, r;
            if (!cel.TryGetValue(col + n, out c))
            {
                if (!lin.TryGetValue(n, out r))
                {
                    r = Doc.CreateElement("row", Ns);
                    r.SetAttribute("r", n.ToString());
                    dados.AppendChild(r); // só acontece depois da última linha do modelo
                    lin[n] = r;
                }
                c = Doc.CreateElement("c", Ns);
                c.SetAttribute("r", col + n);
                XmlNode antes = null;
                foreach (XmlElement x in r.ChildNodes)
                {
                    string cx = x.GetAttribute("r").TrimEnd("0123456789".ToCharArray());
                    if (cx.Length > col.Length || (cx.Length == col.Length && string.CompareOrdinal(cx, col) > 0)) { antes = x; break; }
                }
                r.InsertBefore(c, antes);
                cel[col + n] = c;
            }
            if (estilo != null) c.SetAttribute("s", estilo);
            while (c.FirstChild != null) c.RemoveChild(c.FirstChild);
            c.RemoveAttribute("t");
            return c;
        }

        void Filho(XmlElement c, string nome, string texto)
        {
            var e = Doc.CreateElement(nome, Ns);
            e.InnerText = texto;
            c.AppendChild(e);
        }

        public void Texto(string col, int n, string t, string estilo = null)
        {
            var c = Celula(col, n, estilo);
            if (string.IsNullOrEmpty(t)) return;
            c.SetAttribute("t", "inlineStr");
            var i = Doc.CreateElement("is", Ns);
            var e = Doc.CreateElement("t", Ns);
            e.InnerText = Regex.Replace(t, "[\\x00-\\x08\\x0B\\x0C\\x0E-\\x1F\\uFFFE\\uFFFF]", "");
            var esp = Doc.CreateAttribute("xml", "space", "http://www.w3.org/XML/1998/namespace");
            esp.Value = "preserve";
            e.Attributes.Append(esp);
            i.AppendChild(e);
            c.AppendChild(i);
        }
        public void Numero(string col, int n, decimal v, string estilo = null) { Filho(Celula(col, n, estilo), "v", Num(v)); }
        public void Formula(string col, int n, string f, decimal v)
        {
            var c = Celula(col, n, null);
            Filho(c, "f", f);
            Filho(c, "v", Num(v));
        }
        public void Juntar(string faixa)
        {
            var m = (XmlElement)Doc.GetElementsByTagName("mergeCells", Ns)[0];
            var e = Doc.CreateElement("mergeCell", Ns);
            e.SetAttribute("ref", faixa);
            m.AppendChild(e);
            m.SetAttribute("count", m.ChildNodes.Count.ToString());
        }
        public void Largura(int col, decimal v)
        {
            var e = Doc.CreateElement("col", Ns);
            e.SetAttribute("customWidth", "1");
            e.SetAttribute("min", col.ToString());
            e.SetAttribute("max", col.ToString());
            e.SetAttribute("width", Num(v));
            Doc.GetElementsByTagName("cols", Ns)[0].AppendChild(e);
        }
        // dia 0 = sem dia anotado
        public void Data(string col, int n, long dia, string estilo)
        {
            if (dia > 0) Numero(col, n, dia, estilo); else Texto(col, n, "-", estilo);
        }
    }

    static string Num(decimal v) { return v.ToString(CultureInfo.InvariantCulture); }
    static decimal Reais(object centavos) { return Convert.ToInt64(centavos) / 100m; }
    static object[] Lista(object o) { return (object[])o; }

    static void Gravar(ZipArchive z, string nome, string texto)
    {
        using (var w = new StreamWriter(z.CreateEntry(nome).Open(), new UTF8Encoding(false))) w.Write(texto);
    }

    public static byte[] Gerar(string json, string modelo)
    {
        var tudo = (Dictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json);
        var partes = new Dictionary<string, string>();
        using (var z = ZipFile.OpenRead(modelo))
            foreach (var e in z.Entries)
                using (var r = new StreamReader(e.Open(), Encoding.UTF8)) partes[e.FullName] = r.ReadToEnd();

        var meses = Lista(tudo["meses"]);
        int atual = Convert.ToInt32(tudo["atual"]);
        var tipos = new StringBuilder(Cab + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
            "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
            "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" +
            "<Override PartName=\"/xl/theme/theme1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.theme+xml\"/>");
        var abas = new StringBuilder();
        var rels = new StringBuilder(Cab + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
        var saida = new MemoryStream();
        using (var z = new ZipArchive(saida, ZipArchiveMode.Create, true))
        {
            var listas = Lista(tudo["listas"]);
            for (int i = 0; i <= meses.Length + listas.Length; i++)
            {
                int n = i + 1;
                string nome = "Lançamentos", xml;
                if (i < meses.Length)
                {
                    var m = (Dictionary<string, object>)meses[i];
                    nome = (string)m["aba"];
                    xml = Mes(m, partes["sheet.xml"], Convert.ToInt64(tudo["hoje"]));
                    if (i == atual) xml = xml.Replace("<sheetView workbookViewId=\"0\"", "<sheetView tabSelected=\"1\" workbookViewId=\"0\"");
                    Gravar(z, "xl/worksheets/_rels/sheet" + n + ".xml.rels", Cab + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"" + Rel + "/drawing\" Target=\"../drawings/drawing" + n + ".xml\"/></Relationships>");
                    Gravar(z, "xl/drawings/drawing" + n + ".xml", partes["drawing.xml"]);
                    tipos.Append("<Override PartName=\"/xl/drawings/drawing" + n + ".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.drawing+xml\"/>");
                    var dr = new StringBuilder(Cab + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
                    for (int g = 1; g <= 3; g++)
                    {
                        int k = i * 3 + g;
                        Gravar(z, "xl/charts/chart" + k + ".xml", partes["chart" + g + ".xml"].Replace("'MODELO'!", "'" + nome + "'!")
                            .Replace("$20<", "$" + (9 + Math.Min(11, Lista(m["fixos"]).Length)) + "<"));
                        dr.Append("<Relationship Id=\"rId" + g + "\" Type=\"" + Rel + "/chart\" Target=\"../charts/chart" + k + ".xml\"/>");
                        tipos.Append("<Override PartName=\"/xl/charts/chart" + k + ".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.drawingml.chart+xml\"/>");
                    }
                    Gravar(z, "xl/drawings/_rels/drawing" + n + ".xml.rels", dr + "</Relationships>");
                }
                else if (i == meses.Length)
                    xml = Tabela(new[] { "DATA", "MÊS", "CATEGORIA", "DESCRIÇÃO", "PARCELA", "VALOR" }, "dcttcv", new[] { 12, 10, 16, 34, 12, 14 }, Lista(tudo["todos"]));
                else
                {
                    var t = (Dictionary<string, object>)listas[i - meses.Length - 1];
                    nome = (string)t["nome"];
                    xml = Tabela(Array.ConvertAll(Lista(t["cab"]), v => (string)v), (string)t["tipos"], Array.ConvertAll(Lista(t["larg"]), v => Convert.ToInt32(v)), Lista(t["linhas"]));
                }
                Gravar(z, "xl/worksheets/sheet" + n + ".xml", xml);
                tipos.Append("<Override PartName=\"/xl/worksheets/sheet" + n + ".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
                abas.Append("<sheet name=\"" + SecurityElement.Escape(nome) + "\" sheetId=\"" + n + "\" r:id=\"rId" + n + "\"/>");
                rels.Append("<Relationship Id=\"rId" + n + "\" Type=\"" + Rel + "/worksheet\" Target=\"worksheets/sheet" + n + ".xml\"/>");
            }
            rels.Append("<Relationship Id=\"rId900\" Type=\"" + Rel + "/styles\" Target=\"styles.xml\"/><Relationship Id=\"rId901\" Type=\"" + Rel + "/theme\" Target=\"theme/theme1.xml\"/></Relationships>");
            Gravar(z, "xl/_rels/workbook.xml.rels", rels.ToString());
            Gravar(z, "xl/workbook.xml", Cab + "<workbook xmlns=\"" + Ns + "\" xmlns:r=\"" + Rel + "\"><workbookPr/><bookViews><workbookView activeTab=\"" + atual +
                "\" firstSheet=\"" + Math.Max(0, atual - 4) + "\"/></bookViews><sheets>" + abas + "</sheets><calcPr fullCalcOnLoad=\"1\"/></workbook>");
            Gravar(z, "xl/styles.xml", partes["styles.xml"]);
            Gravar(z, "xl/theme/theme1.xml", partes["theme1.xml"]);
            Gravar(z, "[Content_Types].xml", tipos + "</Types>");
            Gravar(z, "_rels/.rels", Cab + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"" + Rel + "/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
        }
        return saida.ToArray();
    }

    static string Mes(Dictionary<string, object> m, string modelo, long hoje)
    {
        var a = new Aba(modelo);
        var cats = (Dictionary<string, object>)m["cats"];
        // categoria, coluna da data, coluna do valor, linha no quadro Gastos
        var cols = new[] {
            new[] { "uber", "A", "B", "8", "93" }, new[] { "ifood", "C", "D", "7", "95" }, new[] { "mercado", "E", "F", "6", "95" },
            new[] { "farmacia", "G", "H", "5", "95" }, new[] { "restaurante", "I", "J", "4", "95" }, new[] { "diversos", "K", "L", "9", "95" } };
        decimal gastos = 0;
        foreach (var c in cols)
        {
            var l = Lista(cats[c[0]]);
            decimal t = 0;
            for (int i = 0; i < l.Length; i++)
            {
                var x = Lista(l[i]);
                int n = Primeira + i;
                a.Data(c[1], n, Convert.ToInt64(x[0]), c[4]);
                a.Numero(c[2], n, Reais(x[1]), "94");
                if (c[0] == "diversos") { a.Texto("M", n, (string)x[2], "97"); a.Texto("N", n, (string)x[3], "98"); }
                t += Reais(x[1]);
            }
            a.Formula(c[2], 6, "SUM(" + c[2] + Primeira + ":" + c[2] + Math.Max(Ultima, Primeira + l.Length - 1) + ")", t);
            a.Formula("Q", int.Parse(c[3]), c[2] + "6", t);
            gastos += t;
        }
        gastos += Quadro(a, Lista(m["fixos"]), 10, 20, "Outras contas fixas");
        decimal renda = Quadro(a, Lista(m["renda"]), 25, 29, "Outras rendas"), sobra = renda - gastos;
        a.Formula("Q", 2, "SUM(Q4:Q20)", gastos);
        a.Formula("A", 2, "Q2", gastos);
        a.Formula("T", 2, "Q2", gastos);
        a.Formula("Q", 23, "SUM(Q25:Q29)", renda);
        a.Formula("T", 3, "Q23-T2", sobra);
        a.Formula("T", 7, "0.5*T3", sobra * 0.5m);
        a.Formula("T", 8, "0.3*T3", sobra * 0.3m);
        a.Numero("I", 2, hoje);
        a.Numero("A", 4, Convert.ToInt64(m["ini"]));
        if (m["pais"] != null) Pais(a, Lista(m["pais"]), hoje);
        return a.Doc.OuterXml;
    }

    // contas da mãe (AD a AF) e do pai (AH a AJ): em cima as de todo mês, embaixo as outras.
    // as que não somam ficam no fim de cada parte, fora da fórmula
    static void Pais(Aba a, object[] quem, long hoje)
    {
        var cols = new[] { new[] { "AD", "AE", "AF" }, new[] { "AH", "AI", "AJ" } };
        int fixas = Math.Max(6, Math.Max(Lista(Lista(quem[0])[0]).Length, Lista(Lista(quem[1])[0]).Length)), outras = 7 + fixas + 1;
        decimal tudo = 0;
        string dia = new DateTime(1899, 12, 30).AddDays(hoje).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        foreach (var c in new[] { "AE", "AF", "AG", "AH", "AI" }) { a.Texto(c, 1, "", "2"); a.Texto(c, 2, "", "2"); }
        a.Texto("AD", 1, "VALOR TOTAL", "42"); a.Texto("AJ", 1, "", "3"); a.Texto("AJ", 2, "", "3");
        a.Juntar("AD1:AJ1"); a.Juntar("AD2:AJ2");
        for (int q = 0; q < 2; q++)
        {
            bool mae = q == 0;
            var k = cols[q];
            a.Texto(k[0], 4, "ATUALIZADO EM " + dia, "44");
            a.Texto(k[0], 5, mae ? "CONTAS MÃE" : "CONTAS PAI", mae ? "142" : "54");
            a.Texto(k[0], outras, "OUTRAS CONTAS", mae ? "142" : "54");
            foreach (int n in new[] { 4, 5, outras }) { a.Texto(k[1], n, "", "2"); a.Texto(k[2], n, "", "3"); a.Juntar(k[0] + n + ":" + k[2] + n); }
            decimal t = 0;
            var soma = new List<string>();
            for (int parte = 0; parte < 2; parte++)
            {
                var l = Lista(Lista(quem[q])[parte]);
                int de = parte == 0 ? 7 : outras + 1, somam = 0;
                for (int i = 0; i < l.Length; i++)
                {
                    var x = Lista(l[i]);
                    bool fora = (bool)x[3];
                    int n = de + i;
                    a.Texto(k[0], n, (string)x[0], fora ? "104" : parte == 0 ? (mae ? "147" : "79") : (mae ? "151" : "112"));
                    string ev = fora ? "105" : parte == 0 ? (mae ? "78" : "80") : (mae ? "110" : "113"); if (x[1] == null) a.Texto(k[1], n, "", ev); else a.Numero(k[1], n, Reais(x[1]), ev);
                    if (parte == 0) { a.Texto(k[2], n, "", "3"); a.Juntar(k[1] + n + ":" + k[2] + n); }
                    else a.Texto(k[2], n, (string)x[2], mae ? "111" : "152");
                    if (!fora) { somam++; if (x[1] != null) t += Reais(x[1]); }
                }
                if (somam > 0) soma.Add(k[1] + de + ":" + k[1] + (de + somam - 1));
            }
            a.Texto(k[0], 6, "VALOR TOTAL", "72");
            a.Numero(k[1], 6, 0, mae ? "71" : "73");
            if (soma.Count > 0) a.Formula(k[1], 6, "SUM(" + string.Join(",", soma) + ")", t);
            a.Texto(k[2], 6, "", "3"); a.Juntar(k[1] + "6:" + k[2] + "6");
            tudo += t;
        }
        a.Numero("AD", 2, 0, "118");
        a.Formula("AD", 2, "SUM(AE6,AI6)", tudo);
        a.Largura(29, 5); a.Largura(30, 33.75m); a.Largura(33, 3.63m); a.Largura(34, 25); a.Largura(35, 15);
    }

    // nome e valor em P e Q; se não couber, a última linha soma o resto
    static decimal Quadro(Aba a, object[] l, int de, int ate, string resto)
    {
        decimal t = 0, sobra = 0;
        int cabe = ate - de + 1;
        for (int i = 0; i < l.Length; i++)
        {
            var x = Lista(l[i]);
            decimal v = Reais(x[1]);
            t += v;
            if (l.Length > cabe && i >= cabe - 1) { sobra += v; continue; }
            a.Texto("P", de + i, (string)x[0], "30");
            a.Numero("Q", de + i, v, "126");
        }
        if (l.Length > cabe) { a.Texto("P", ate, resto, "30"); a.Numero("Q", ate, sobra, "126"); }
        return t;
    }

    // lista simples com filtro. tipos: d data, t texto, c texto no centro, n número, v valor em centavos
    static string Tabela(string[] cab, string tipos, int[] larg, object[] l)
    {
        var cols = new StringBuilder();
        for (int c = 0; c < cab.Length; c++) cols.Append("<col min=\"" + (c + 1) + "\" max=\"" + (c + 1) + "\" width=\"" + larg[c] + "\" customWidth=\"1\"/>");
        var a = new Aba("<worksheet xmlns=\"" + Ns + "\"><sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>" +
            "<sheetFormatPr defaultRowHeight=\"15.75\"/><cols>" + cols + "</cols><sheetData/><autoFilter ref=\"A1:" + (char)('A' + cab.Length - 1) + (l.Length + 1) + "\"/></worksheet>");
        for (int c = 0; c < cab.Length; c++) a.Texto(((char)('A' + c)).ToString(), 1, cab[c], "22");
        for (int i = 0; i < l.Length; i++)
        {
            var x = Lista(l[i]);
            for (int c = 0; c < cab.Length; c++)
            {
                string col = ((char)('A' + c)).ToString();
                int n = i + 2;
                if (tipos[c] == 'd') a.Data(col, n, Convert.ToInt64(x[c]), "95");
                else if (tipos[c] == 'v' && x[c] == null) a.Texto(col, n, "", "94");
                else if (tipos[c] == 'v') a.Numero(col, n, Reais(x[c]), "94");
                else if (tipos[c] == 'n' && x[c] != null) a.Numero(col, n, Convert.ToDecimal(x[c]), "187");
                else a.Texto(col, n, x[c] as string, tipos[c] == 't' ? "98" : "97");
            }
        }
        return a.Doc.OuterXml;
    }
}
