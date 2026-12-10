using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace VLibrasAdaptorApp
{
    public class SubtitleCueItem
    {
        public int Index { get; set; }
        public double StartSec { get; set; }
        public double EndSec { get; set; }
        public string StartText { get; set; }
        public string EndText { get; set; }
        public string Text { get; set; }
        public string Gloss { get; set; }

        public SubtitleCueItem()
        {
            StartText = "00:00,0";
            EndText = "00:02,0";
            Text = "";
            Gloss = "";
        }
    }

    public class LibrasGlossEngine
    {
        private readonly HashSet<string> _exactSigns = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _asciiSigns = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly HashSet<string> _stopwords;
        private readonly HashSet<string> _enclitics;
        private readonly Dictionary<string, string> _encliticMeaning;
        private readonly Dictionary<string, string> _irregular;
        private readonly Dictionary<string, string> _shortFallback;
        private static readonly Regex TokenRegex = new Regex(@"[A-Za-zÀ-ÖØ-öø-ÿ0-9_]+(?:-[A-Za-zÀ-ÖØ-öø-ÿ0-9]+)*", RegexOptions.Compiled);

        private static readonly Regex[][] PhraseRewrites = new Regex[][] { };
        private static readonly string[][] PhrasePatterns = new string[][]
        {
            new string[] { @"\bo\s+que\s+foi\b", "O_QUE ACONTECER" },
            new string[] { @"\bao\s+fundo\b", "ATRÁS" },
            new string[] { @"\bno\s+fundo\b", "ATRÁS" },
            new string[] { @"\ba\s+gente\b", "NÓS" },
            new string[] { @"\bsei\s+l[aá]\b", "NÃO SABER" },
            new string[] { @"\bcom\s+certeza\b", "CERTEZA" },
            new string[] { @"\bde\s+repente\b", "RÁPIDO SURPRESA" },
            new string[] { @"\bem\s+sil[êe]ncio\b", "SILÊNCIO" },
            new string[] { @"\bvoz\s+baixa\b", "VOZ BAIXO" }
        };

        private static readonly string[][] VerbSuffixes = new string[][]
        {
            new string[] { "ÁVAMOS", "AR" },
            new string[] { "ARÍAMOS", "AR" },
            new string[] { "ERÍAMOS", "ER" },
            new string[] { "IRÍAMOS", "IR" },
            new string[] { "ANDO", "AR" },
            new string[] { "ENDO", "ER" },
            new string[] { "INDO", "IR" },
            new string[] { "ARAM", "AR" },
            new string[] { "ERAM", "ER" },
            new string[] { "IRAM", "IR" },
            new string[] { "ARÃO", "AR" },
            new string[] { "ERÃO", "ER" },
            new string[] { "IRÃO", "IR" },
            new string[] { "ARIA", "AR" },
            new string[] { "ERIA", "ER" },
            new string[] { "IRIA", "IR" },
            new string[] { "AVAM", "AR" },
            new string[] { "ASSE", "AR" },
            new string[] { "ESSE", "ER" },
            new string[] { "ISSE", "IR" },
            new string[] { "AMOS", "AR", "ER", "IR" },
            new string[] { "EMOS", "ER", "AR" },
            new string[] { "IMOS", "IR" },
            new string[] { "AVA", "AR" },
            new string[] { "IAM", "ER", "IR" },
            new string[] { "ARÁ", "AR" },
            new string[] { "ERÁ", "ER" },
            new string[] { "IRÁ", "IR" },
            new string[] { "ADO", "AR" },
            new string[] { "ADA", "AR" },
            new string[] { "IDO", "ER", "IR" },
            new string[] { "IDA", "ER", "IR" },
            new string[] { "OU", "AR" },
            new string[] { "EI", "AR" },
            new string[] { "EU", "ER" },
            new string[] { "IU", "IR" },
            new string[] { "IA", "ER", "IR" },
            new string[] { "AM", "AR", "ER", "IR" },
            new string[] { "EM", "ER", "IR", "AR" }
        };

        public int SignCount { get { return _exactSigns.Count; } }

        public LibrasGlossEngine(string signsFilePath)
        {
            _stopwords = new HashSet<string>(new string[]
            {
                "O","A","OS","AS","UM","UMA","UNS","UMAS",
                "DE","DO","DA","DOS","DAS","DUM","DUMA",
                "EM","NO","NA","NUM","NUMA",
                "AO","AOS","À","ÀS","PELO","PELA","PELOS","PELAS",
                "E","QUE","SE","LHE","LHES",
                "É","SÃO","SOU","SOMOS","ESTÁ","ESTÃO","ESTOU","ESTAMOS"
            }, StringComparer.Ordinal);

            _enclitics = new HashSet<string>(new string[]
            {
                "SE","ME","TE","NOS","VOS","LHE","LHES",
                "O","A","OS","AS","LO","LA","LOS","LAS","NO","NA","NAS"
            }, StringComparer.Ordinal);

            _encliticMeaning = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                {"ME","EU"},{"TE","VOCÊ"},{"NOS","NÓS"},{"LHE","ELE"},{"LHES","ELES"}
            };

            _shortFallback = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                {"É","SIM"},{"E","SIM"},{"SOU","EU"},{"SOMOS","NÓS"},{"SÃO","SIM"},
                {"ESTÁ","ESTAR"},{"ESTOU","ESTAR"},{"ESTAMOS","ESTAR"},{"ESTÃO","ESTAR"},{"QUE","O_QUE"}
            };

            _irregular = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                {"VC","VOCÊ"},{"VCS","VOCÊ"},{"VOCES","VOCÊ"},{"VOCÊS","VOCÊ"},
                {"TB","TAMBÉM"},{"TBM","TAMBÉM"},{"PQ","PORQUE"},{"QDO","QUANDO"},{"NAO","NÃO"},
                {"PFV","POR_FAVOR"},{"BLZ","TUDO_BEM"},{"OBG","OBRIGADO"},{"OBRIGADA","OBRIGADO"},
                {"BEM-VINDA","BEM_VINDO"},{"BEM-VINDO","BEM_VINDO"},{"BEMVINDO","BEM_VINDO"},{"BEMVINDA","BEM_VINDO"},
                {"ME","EU"},{"MIM","EU"},{"COMIGO","EU"},
                {"TE","VOCÊ"},{"TI","VOCÊ"},{"CONTIGO","VOCÊ"},
                {"NOS","NÓS"},{"CONOSCO","NÓS"},
                {"MINHA","MEU"},{"MEUS","MEU"},{"MINHAS","MEU"},
                {"SUA","SEU"},{"SEUS","SEU"},{"SUAS","SEU"},
                {"TUA","TEU"},{"TEUS","TEU"},{"TUAS","TEU"},
                {"NOSSA","NOSSO"},{"NOSSOS","NOSSO"},{"NOSSAS","NOSSO"},
                {"ESTA","ESSE"},{"ESTE","ESSE"},{"ISTO","ISSO"},{"ESSA","ESSE"},{"ESSES","ESSE"},{"ESSAS","ESSE"},
                {"AQUELA","AQUELE"},{"AQUELES","AQUELE"},{"AQUELAS","AQUELE"},{"AQUILO","AQUELE"},
                {"FOI","IR"},{"FORAM","IR"},{"FUI","IR"},{"FOMOS","IR"},
                {"ERA","PASSADO"},{"ERAM","PASSADO"},{"ESTAVA","ESTAR"},{"ESTAVAM","ESTAR"},{"ESTEVE","ESTAR"},
                {"SEJA","SER"},{"SEJAM","SER"},{"ESTEJA","ESTAR"},{"ESTEJAM","ESTAR"},
                {"TEM","TER"},{"TENHO","TER"},{"TEMOS","TER"},{"TÊM","TER"},{"TINHA","TER"},{"TINHAM","TER"},
                {"TEVE","TER"},{"TIVERAM","TER"},{"TENHA","TER"},{"TENHAM","TER"},{"HÁ","TER"},{"HAVIA","TER"},{"HOUVE","TER"},
                {"VOU","IR"},{"VAI","IR"},{"VAMOS","IR"},{"VÃO","IR"},{"VÁ","IR"},{"IA","IR"},{"IAM","IR"},
                {"VENHO","VIR"},{"VEM","VIR"},{"VÊM","VIR"},{"VEIO","VIR"},{"VIERAM","VIR"},{"VENHA","VIR"},{"VENHAM","VIR"},
                {"FAÇO","FAZER"},{"FAZ","FAZER"},{"FAZEM","FAZER"},{"FEZ","FAZER"},{"FIZ","FAZER"},
                {"FIZERAM","FAZER"},{"FAZENDO","FAZER"},{"FEITO","FAZER"},{"FAÇA","FAZER"},{"FAÇAM","FAZER"},
                {"DIGO","DIZER"},{"DIZ","DIZER"},{"DIZEM","DIZER"},{"DISSE","DIZER"},{"DISSERAM","DIZER"},{"DITO","DIZER"},{"DIGA","DIZER"},{"DIGAM","DIZER"},
                {"TRAGO","TRAZER"},{"TRAZ","TRAZER"},{"TROUXE","TRAZER"},{"TROUXERAM","TRAZER"},{"TRAGA","TRAZER"},
                {"POSSO","PODER"},{"PODE","PODER"},{"PODEM","PODER"},{"PODIA","PODER"},{"PÔDE","PODER"},{"PUDERAM","PODER"},{"POSSA","PODER"},
                {"QUERO","QUERER"},{"QUER","QUERER"},{"QUEREM","QUERER"},{"QUIS","QUERER"},{"QUERIA","QUERER"},{"QUEIRA","QUERER"},
                {"SEI","SABER"},{"SABE","SABER"},{"SABEM","SABER"},{"SABIA","SABER"},{"SOUBE","SABER"},{"SAIBA","SABER"},
                {"VEJO","VER"},{"VÊ","VER"},{"VEEM","VER"},{"VI","VER"},{"VIU","VER"},{"VIRAM","VER"},{"VISTO","VER"},{"VENDO","VER"},{"VEJA","VER"},{"VEJAM","VER"},
                {"OUÇO","OUVIR"},{"OUVE","OUVIR"},{"OUVEM","OUVIR"},{"OUVI","OUVIR"},{"OUVIU","OUVIR"},{"OUVIRAM","OUVIR"},{"OUÇA","OUVIR"},{"OUÇAM","OUVIR"},
                {"PEÇO","PEDIR"},{"PEDE","PEDIR"},{"PEDIU","PEDIR"},{"PEDIRAM","PEDIR"},{"PEÇA","PEDIR"},
                {"SINTO","SENTIR"},{"SENTE","SENTIR"},{"SENTIU","SENTIR"},{"SINTA","SENTIR"},
                {"DOU","DAR"},{"DÁ","DAR"},{"DÃO","DAR"},{"DEI","DAR"},{"DEU","DAR"},{"DERAM","DAR"},{"DÊ","DAR"},
                {"PONHO","COLOCAR"},{"PÕE","COLOCAR"},{"PÔS","COLOCAR"},{"PUSERAM","COLOCAR"},{"PONHA","COLOCAR"},
                {"SAIO","SAIR"},{"SAI","SAIR"},{"SAIU","SAIR"},{"SAÍRAM","SAIR"},{"SAIA","SAIR"},
                {"CAIO","CAIR"},{"CAI","CAIR"},{"CAIU","CAIR"},{"CAÍRAM","CAIR"},{"CAIA","CAIR"},
                {"PRECISO","PRECISAR"},{"PRECISA","PRECISAR"},{"PRECISAM","PRECISAR"},
                {"CONSIGO","CONSEGUIR"},{"CONSEGUE","CONSEGUIR"},{"CONSEGUEM","CONSEGUIR"},{"CONSEGUIU","CONSEGUIR"},
                {"SIGO","SEGUIR"},{"SEGUE","SEGUIR"},{"SEGUIU","SEGUIR"},{"SIGA","SEGUIR"},
                {"DURMO","DORMIR"},{"DORME","DORMIR"},{"DORMIU","DORMIR"},
                {"FICO","FICAR"},{"FICA","FICAR"},{"FICOU","FICAR"},{"FICARAM","FICAR"},{"FIQUE","FICAR"},
                {"FALO","FALAR"},{"FALA","FALAR"},{"FALOU","FALAR"},{"FALANDO","FALAR"},{"FALE","FALAR"},
                {"TENSO","TENSÃO"},{"TENSA","TENSÃO"},{"TENSOS","TENSÃO"},{"TENSAS","TENSÃO"},
                {"FUNDO","ATRÁS"},{"LEVE","SUAVE"},{"LEVEMENTE","SUAVE"},{"SUAVEMENTE","SUAVE"},
                {"DEVAGARINHO","DEVAGAR"},{"RAPIDINHO","RÁPIDO"},{"POUQUINHO","POUCO"},{"PERTINHO","PERTO"},
                {"SOZINHA","SOZINHO"},{"CRIANCINHA","CRIANÇA"},{"CRIANÇAS","CRIANÇA"},
                {"RISOS","RIR"},{"RISADA","RIR"},{"RISADAS","RIR"},{"RINDO","RIR"},{"GARGALHADA","RIR"},{"GARGALHADAS","RIR"},
                {"APLAUSOS","APLAUSO"},{"APLAUDINDO","APLAUDIR"},
                {"CHORANDO","CHORAR"},{"CHORO","CHORAR"},{"SOLUÇOS","CHORAR"},
                {"GRITANDO","GRITAR"},{"GRITO","GRITAR"},{"GRITOS","GRITAR"},{"BERRO","GRITAR"},
                {"SUSPIRO","SUSPIRAR"},{"SUSPIROS","SUSPIRAR"},{"SUSPIRANDO","SUSPIRAR"},
                {"SUSSURRO","VOZ"},{"SUSSURROS","VOZ"},{"SUSSURRANDO","VOZ"},{"MURMÚRIO","VOZ"},
                {"PASSOS","PASSO"},{"BATIDA","BATER"},{"BATIDAS","BATER"},{"BATENDO","BATER"},
                {"ABRINDO","ABRIR"},{"FECHANDO","FECHAR"},{"TOCANDO","TOCAR"},
                {"BARULHOS","BARULHO"},{"RUÍDO","BARULHO"},{"RUÍDOS","BARULHO"},
                {"EXPLOSÕES","EXPLOSÃO"},{"TIROS","TIRO"},{"TROVÕES","TROVÃO"},
                {"PLATÉIA","PÚBLICO"},{"PLATEIA","PÚBLICO"}
            };

            LoadSigns(signsFilePath);
        }

        private void LoadSigns(string path)
        {
            if (File.Exists(path))
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string s = lines[i].Trim();
                    if (s.Length == 0) continue;
                    _exactSigns.Add(s);
                    string asc = StripAccents(s);
                    if (!_asciiSigns.ContainsKey(asc) || s == asc)
                        _asciiSigns[asc] = s;
                }
            }
            if (_exactSigns.Count == 0)
            {
                string alpha = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
                for (int i = 0; i < alpha.Length; i++)
                {
                    string c = alpha[i].ToString();
                    _exactSigns.Add(c);
                    _asciiSigns[c] = c;
                }
            }
        }

        public static string StripAccents(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            string norm = input.Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder(norm.Length);
            for (int i = 0; i < norm.Length; i++)
            {
                UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(norm[i]);
                if (cat != UnicodeCategory.NonSpacingMark)
                    sb.Append(norm[i]);
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        public string ResolveSign(string candidate)
        {
            if (string.IsNullOrEmpty(candidate)) return null;
            string up = candidate.ToUpperInvariant();
            if (_exactSigns.Contains(up)) return up;
            string asc = StripAccents(up);
            string hit;
            if (_asciiSigns.TryGetValue(asc, out hit)) return hit;
            return null;
        }

        private string TryVerbStems(string stem, string[] endings, int startIndex)
        {
            for (int k = startIndex; k < endings.Length; k++)
            {
                string end = endings[k];
                List<string> stems = new List<string>(3);
                stems.Add(stem);
                if (end == "AR")
                {
                    if (stem.EndsWith("QU", StringComparison.Ordinal)) stems.Add(stem.Substring(0, stem.Length - 2) + "C");
                    else if (stem.EndsWith("GU", StringComparison.Ordinal)) stems.Add(stem.Substring(0, stem.Length - 2) + "G");
                    else if (stem.EndsWith("Ç", StringComparison.Ordinal)) stems.Add(stem.Substring(0, stem.Length - 1) + "C");
                    else if (stem.EndsWith("C", StringComparison.Ordinal)) stems.Add(stem.Substring(0, stem.Length - 1) + "Ç");
                }
                else if (end == "ER" || end == "IR")
                {
                    if (stem.EndsWith("C", StringComparison.Ordinal)) stems.Add(stem.Substring(0, stem.Length - 1) + "Ç");
                    else if (stem.EndsWith("J", StringComparison.Ordinal)) stems.Add(stem.Substring(0, stem.Length - 1) + "G");
                    else if (stem.EndsWith("G", StringComparison.Ordinal)) stems.Add(stem + "U");
                    else if (stem.EndsWith("GU", StringComparison.Ordinal)) stems.Add(stem.Substring(0, stem.Length - 1));
                }
                for (int s = 0; s < stems.Count; s++)
                {
                    if (stems[s].Length >= 2)
                    {
                        string hit = ResolveSign(stems[s] + end);
                        if (hit != null) return hit;
                    }
                }
            }
            return null;
        }

        private string TryDiminutiveOrSuperlative(string up)
        {
            string asc = StripAccents(up);
            string[] sups = new string[] { "ISSIMOS", "ISSIMAS", "ISSIMO", "ISSIMA" };
            for (int i = 0; i < sups.Length; i++)
            {
                if (asc.EndsWith(sups[i], StringComparison.Ordinal) && up.Length > sups[i].Length + 2)
                {
                    string b = up.Substring(0, up.Length - sups[i].Length);
                    string h = ResolveSign(b + "O") ?? ResolveSign(b + "A") ?? ResolveSign(b + "E") ?? ResolveSign(b);
                    if (h != null) return h;
                }
            }

            string[] zims = new string[] { "ZINHOS", "ZINHAS", "ZINHO", "ZINHA" };
            for (int i = 0; i < zims.Length; i++)
            {
                if (up.EndsWith(zims[i], StringComparison.Ordinal) && up.Length > zims[i].Length + 2)
                {
                    string b = up.Substring(0, up.Length - zims[i].Length);
                    string h = ResolveSign(b);
                    if (h != null) return h;
                }
            }

            string[] dims = new string[] { "INHOS", "INHAS", "INHO", "INHA" };
            for (int i = 0; i < dims.Length; i++)
            {
                if (up.EndsWith(dims[i], StringComparison.Ordinal) && up.Length > dims[i].Length + 2)
                {
                    string st = up.Substring(0, up.Length - dims[i].Length);
                    List<string> cands = new List<string>(7);
                    cands.Add(st + "O");
                    cands.Add(st + "A");
                    cands.Add(st + "E");
                    cands.Add(st);
                    if (st.EndsWith("QU", StringComparison.Ordinal))
                    {
                        cands.Add(st.Substring(0, st.Length - 2) + "CO");
                        cands.Add(st.Substring(0, st.Length - 2) + "CA");
                        cands.Add(st + "E");
                    }
                    else if (st.EndsWith("GU", StringComparison.Ordinal))
                    {
                        cands.Add(st.Substring(0, st.Length - 2) + "GO");
                        cands.Add(st.Substring(0, st.Length - 2) + "GA");
                    }
                    else if (st.EndsWith("C", StringComparison.Ordinal))
                    {
                        cands.Add(st.Substring(0, st.Length - 1) + "ÇO");
                        cands.Add(st.Substring(0, st.Length - 1) + "ÇA");
                    }
                    for (int c = 0; c < cands.Count; c++)
                    {
                        string h = ResolveSign(cands[c]);
                        if (h != null) return h;
                    }
                }
            }
            return null;
        }

        private string StemAndMatch(string word)
        {
            string up = word.ToUpperInvariant();

            string irr;
            if (_irregular.TryGetValue(up, out irr) || _irregular.TryGetValue(StripAccents(up), out irr))
            {
                string irrHit = ResolveSign(irr);
                if (irrHit != null) return irrHit;
            }

            string hit = ResolveSign(up);
            if (hit != null) return hit;

            if (up.IndexOf('-') >= 0)
            {
                hit = ResolveSign(up.Replace('-', '_'));
                if (hit != null) return hit;
                hit = ResolveSign(up.Replace("-", ""));
                if (hit != null) return hit;
            }

            hit = TryDiminutiveOrSuperlative(up);
            if (hit != null) return hit;

            if (up.EndsWith("MENTE", StringComparison.Ordinal) && up.Length > 7)
            {
                string b = up.Substring(0, up.Length - 5);
                hit = ResolveSign(b);
                if (hit != null) return hit;
                if (b.EndsWith("A", StringComparison.Ordinal))
                {
                    hit = ResolveSign(b.Substring(0, b.Length - 1) + "O");
                    if (hit != null) return hit;
                }
            }

            List<string> cands = new List<string>();
            if ((up.EndsWith("ÕES", StringComparison.Ordinal) || up.EndsWith("ÃES", StringComparison.Ordinal) || up.EndsWith("OES", StringComparison.Ordinal)) && up.Length > 4)
                cands.Add(up.Substring(0, up.Length - 3) + "ÃO");
            if (up.EndsWith("AIS", StringComparison.Ordinal) && up.Length > 4)
                cands.Add(up.Substring(0, up.Length - 3) + "AL");
            if ((up.EndsWith("ÉIS", StringComparison.Ordinal) || up.EndsWith("EIS", StringComparison.Ordinal)) && up.Length > 4)
                cands.Add(up.Substring(0, up.Length - 3) + "EL");
            if (up.EndsWith("IS", StringComparison.Ordinal) && up.Length > 4)
                cands.Add(up.Substring(0, up.Length - 2) + "IL");
            if (up.EndsWith("NS", StringComparison.Ordinal) && up.Length > 3)
                cands.Add(up.Substring(0, up.Length - 2) + "M");
            if ((up.EndsWith("RES", StringComparison.Ordinal) || up.EndsWith("ZES", StringComparison.Ordinal) || up.EndsWith("SES", StringComparison.Ordinal)) && up.Length > 4)
                cands.Add(up.Substring(0, up.Length - 2));
            if (up.EndsWith("S", StringComparison.Ordinal) && up.Length > 2)
            {
                string sing = up.Substring(0, up.Length - 1);
                cands.Add(sing);
                if (sing.EndsWith("A", StringComparison.Ordinal) && sing.Length > 2)
                    cands.Add(sing.Substring(0, sing.Length - 1) + "O");
            }
            if (up.EndsWith("A", StringComparison.Ordinal) && up.Length > 3)
                cands.Add(up.Substring(0, up.Length - 1) + "O");

            for (int i = 0; i < cands.Count; i++)
            {
                hit = ResolveSign(cands[i]) ?? TryDiminutiveOrSuperlative(cands[i]);
                if (hit != null) return hit;
            }

            string asc = StripAccents(up);
            for (int i = 0; i < VerbSuffixes.Length; i++)
            {
                string suf = VerbSuffixes[i][0];
                string sufAsc = StripAccents(suf);
                if ((up.EndsWith(suf, StringComparison.Ordinal) || asc.EndsWith(sufAsc, StringComparison.Ordinal)) && up.Length > suf.Length + 1)
                {
                    string stem = up.Substring(0, up.Length - suf.Length);
                    hit = TryVerbStems(stem, VerbSuffixes[i], 1);
                    if (hit != null) return hit;
                }
            }

            if (up.Length >= 4)
            {
                char last = up[up.Length - 1];
                if (last == 'A' || last == 'E' || last == 'O')
                {
                    string stem = up.Substring(0, up.Length - 1);
                    string[] ends = last == 'E' ? new string[] { "ER", "IR", "AR" } : new string[] { "AR", "ER", "IR" };
                    hit = TryVerbStems(stem, ends, 0);
                    if (hit != null) return hit;
                }
            }
            return null;
        }

        private List<string> TrySplitEnclitic(string tok)
        {
            int dash = tok.IndexOf('-');
            if (dash <= 0 || dash != tok.LastIndexOf('-')) return null;
            string verbPart = tok.Substring(0, dash);
            string clitic = tok.Substring(dash + 1);
            string cliticAsc = StripAccents(clitic);
            if (!_enclitics.Contains(clitic) && !_enclitics.Contains(cliticAsc))
                return null;

            List<string> vCands = new List<string>(2);
            if (cliticAsc == "LO" || cliticAsc == "LA" || cliticAsc == "LOS" || cliticAsc == "LAS")
            {
                string vAsc = StripAccents(verbPart);
                if (vAsc.EndsWith("A", StringComparison.Ordinal)) vCands.Add(verbPart.Substring(0, verbPart.Length - 1) + "AR");
                else if (vAsc.EndsWith("E", StringComparison.Ordinal)) vCands.Add(verbPart.Substring(0, verbPart.Length - 1) + "ER");
                else if (vAsc.EndsWith("I", StringComparison.Ordinal)) vCands.Add(verbPart.Substring(0, verbPart.Length - 1) + "IR");
                else if (vAsc.EndsWith("O", StringComparison.Ordinal)) vCands.Add("COLOCAR");
            }
            vCands.Add(verbPart);

            string resolvedVerb = null;
            for (int i = 0; i < vCands.Count; i++)
            {
                resolvedVerb = StemAndMatch(vCands[i]);
                if (resolvedVerb != null) break;
            }
            if (resolvedVerb == null) return null;

            List<string> res = new List<string>(2);
            res.Add(resolvedVerb);
            string pron;
            if (_encliticMeaning.TryGetValue(clitic, out pron) || _encliticMeaning.TryGetValue(cliticAsc, out pron))
            {
                string pHit = ResolveSign(pron);
                if (pHit != null) res.Add(pHit);
            }
            return res;
        }

        public string Translate(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            bool hasMusic = text.IndexOf('♪') >= 0 || text.IndexOf('♫') >= 0;
            string pre = text.Replace('♪', ' ').Replace('♫', ' ');
            for (int p = 0; p < PhrasePatterns.Length; p++)
            {
                pre = Regex.Replace(pre, PhrasePatterns[p][0], PhrasePatterns[p][1], RegexOptions.IgnoreCase);
            }

            MatchCollection mc = TokenRegex.Matches(pre);
            if (mc.Count == 0)
            {
                if (hasMusic) return ResolveSign("MÚSICA") ?? "MÚSICA";
                return "";
            }

            List<string> toks = new List<string>(mc.Count);
            for (int i = 0; i < mc.Count; i++)
                toks.Add(mc[i].Value.ToUpperInvariant());

            List<string> outTokens = new List<string>();
            if (hasMusic && !toks.Contains("MÚSICA") && !toks.Contains("MUSICA"))
            {
                string mHit = ResolveSign("MÚSICA");
                if (mHit != null) outTokens.Add(mHit);
            }

            int idx = 0;
            while (idx < toks.Count)
            {
                if (toks[idx].IndexOf('_') >= 0)
                {
                    string preHit = ResolveSign(toks[idx]);
                    if (preHit != null)
                    {
                        outTokens.Add(preHit);
                        idx++;
                        continue;
                    }
                }

                string compound = null;
                int span = 1;
                int maxW = Math.Min(4, toks.Count - idx);
                for (int w = maxW; w >= 2; w--)
                {
                    string phrase = string.Join("_", toks.GetRange(idx, w).ToArray());
                    string hit = ResolveSign(phrase);
                    if (hit != null)
                    {
                        compound = hit;
                        span = w;
                        break;
                    }
                }
                if (compound != null)
                {
                    outTokens.Add(compound);
                    idx += span;
                    continue;
                }

                string tok = toks[idx];
                idx++;

                bool allDigits = true;
                for (int c = 0; c < tok.Length; c++)
                    if (!char.IsDigit(tok[c])) { allDigits = false; break; }

                if (allDigits)
                {
                    string dHit = ResolveSign(tok);
                    if (dHit != null) outTokens.Add(dHit);
                    else
                    {
                        for (int c = 0; c < tok.Length; c++)
                            outTokens.Add(tok[c].ToString());
                    }
                    continue;
                }

                List<string> encRes = TrySplitEnclitic(tok);
                if (encRes != null)
                {
                    outTokens.AddRange(encRes);
                    continue;
                }

                if (_stopwords.Contains(tok) || _stopwords.Contains(StripAccents(tok)))
                    continue;

                string sign = StemAndMatch(tok);
                if (sign != null)
                {
                    outTokens.Add(sign);
                }
                else
                {
                    if (tok.IndexOf('-') > 0)
                    {
                        string[] subP = tok.Split(new char[] { '-' }, StringSplitOptions.RemoveEmptyEntries);
                        List<string> subResolved = new List<string>();
                        bool allOk = subP.Length > 0;
                        for (int sp = 0; sp < subP.Length; sp++)
                        {
                            string sh = StemAndMatch(subP[sp]);
                            if (sh == null) { allOk = false; break; }
                            subResolved.Add(sh);
                        }
                        if (allOk)
                        {
                            outTokens.AddRange(subResolved);
                            continue;
                        }
                    }
                    string clean = StripAccents(tok);
                    for (int c = 0; c < clean.Length; c++)
                        if (char.IsLetterOrDigit(clean[c]))
                            outTokens.Add(clean[c].ToString());
                }
            }

            if (outTokens.Count == 0 && toks.Count > 0)
            {
                bool isQuestion = text.IndexOf('?') >= 0;
                for (int i = 0; i < toks.Count; i++)
                {
                    string fb;
                    if (_shortFallback.TryGetValue(toks[i], out fb) || _shortFallback.TryGetValue(StripAccents(toks[i]), out fb))
                    {
                        if (isQuestion && fb == "SIM") fb = "VERDADE";
                        string hit = ResolveSign(fb) ?? StemAndMatch(toks[i]);
                        if (hit != null) { outTokens.Add(hit); break; }
                    }
                }
                if (outTokens.Count == 0)
                {
                    string clean = StripAccents(toks[0]);
                    for (int c = 0; c < clean.Length; c++)
                        if (char.IsLetterOrDigit(clean[c]))
                            outTokens.Add(clean[c].ToString());
                }
            }
            return string.Join(" ", outTokens.ToArray());
        }
    }

    public static class SubtitleParser
    {
        private static readonly Regex TimeRegex = new Regex(@"(?:(?<h>\d{1,2}):)?(?<m>\d{2}):(?<s>\d{2})[,.](?<ms>\d{1,3})", RegexOptions.Compiled);
        private static readonly Regex TagStrip = new Regex(@"</?(?:i|b|u|s|font|span|br|p|div|c|ruby|rt|v|lang)\b[^>]*>|\{\\[^}]+\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static string ReadTextSmart(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            if (raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF)
                return Encoding.UTF8.GetString(raw, 3, raw.Length - 3);
            try
            {
                UTF8Encoding utf8Strict = new UTF8Encoding(false, true);
                return utf8Strict.GetString(raw);
            }
            catch
            {
                return Encoding.GetEncoding(1252).GetString(raw);
            }
        }

        public static double ParseTime(string ts)
        {
            Match m = TimeRegex.Match(ts.Trim());
            if (!m.Success) return -1.0;
            int h = m.Groups["h"].Success ? int.Parse(m.Groups["h"].Value) : 0;
            int mins = int.Parse(m.Groups["m"].Value);
            int secs = int.Parse(m.Groups["s"].Value);
            string msStr = m.Groups["ms"].Value.PadRight(3, '0').Substring(0, 3);
            int ms = int.Parse(msStr);
            return h * 3600.0 + mins * 60.0 + secs + (ms / 1000.0);
        }

        public static string FormatSrtTime(double sec)
        {
            if (sec < 0) sec = 0;
            long totalMs = (long)Math.Round(sec * 1000.0);
            long h = totalMs / 3600000L;
            long rem = totalMs % 3600000L;
            long m = rem / 60000L;
            rem = rem % 60000L;
            long s = rem / 1000L;
            long ms = rem % 1000L;
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00},{3:000}", h, m, s, ms);
        }

        public static string FormatShortTime(double sec)
        {
            if (sec < 0) sec = 0;
            int totalTenths = (int)Math.Round(sec * 10.0);
            int m = totalTenths / 600;
            int rem = totalTenths % 600;
            int s = rem / 10;
            int t = rem % 10;
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}.{2}", m, s, t);
        }

        public static string CleanText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = TagStrip.Replace(raw, "");
            s = s.Replace("\\N", " ").Replace("\\n", " ");
            s = Regex.Replace(s, @"\s+", " ").Trim();
            return s;
        }

        public static List<SubtitleCueItem> Parse(string content, string ext, LibrasGlossEngine engine)
        {
            List<SubtitleCueItem> list = new List<SubtitleCueItem>();
            if (string.IsNullOrWhiteSpace(content)) return list;

            string norm = content.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace("\r", "\n");
            string extLow = (ext ?? ".srt").ToLowerInvariant();

            if (extLow == ".ass" || extLow == ".ssa")
            {
                string[] lines = norm.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i];
                    if (!ln.StartsWith("Dialogue:", StringComparison.OrdinalIgnoreCase)) continue;
                    string rest = ln.Substring(9);
                    string[] parts = rest.Split(new char[] { ',' }, 10);
                    if (parts.Length < 10) continue;
                    double st = ParseAssTime(parts[1]);
                    double en = ParseAssTime(parts[2]);
                    string txt = CleanText(parts[9]);
                    if (txt.Length > 0 && en > st)
                    {
                        SubtitleCueItem item = new SubtitleCueItem();
                        item.Index = list.Count + 1;
                        item.StartSec = Math.Round(st, 3);
                        item.EndSec = Math.Round(en, 3);
                        item.StartText = FormatShortTime(st);
                        item.EndText = FormatShortTime(en);
                        item.Text = txt;
                        item.Gloss = engine.Translate(txt);
                        list.Add(item);
                    }
                }
                return list;
            }

            if (norm.IndexOf("-->", StringComparison.Ordinal) >= 0)
            {
                string[] blocks = Regex.Split(norm.Trim(), @"\n\s*\n");
                for (int b = 0; b < blocks.Length; b++)
                {
                    string[] lines = blocks[b].Split('\n');
                    List<string> cleanLines = new List<string>();
                    for (int l = 0; l < lines.Length; l++)
                    {
                        string t = lines[l].Trim();
                        if (t.Length > 0) cleanLines.Add(t);
                    }
                    if (cleanLines.Count == 0) continue;
                    string firstUp = cleanLines[0].ToUpperInvariant();
                    if (firstUp.StartsWith("WEBVTT") || firstUp.StartsWith("NOTE") || firstUp.StartsWith("STYLE"))
                        continue;

                    int arrowIdx = -1;
                    for (int l = 0; l < cleanLines.Count; l++)
                    {
                        if (cleanLines[l].IndexOf("-->", StringComparison.Ordinal) >= 0)
                        {
                            arrowIdx = l;
                            break;
                        }
                    }
                    if (arrowIdx < 0) continue;

                    string[] lr = cleanLines[arrowIdx].Split(new string[] { "-->" }, StringSplitOptions.None);
                    if (lr.Length < 2) continue;
                    string rightToken = lr[1].Trim().Split(' ')[0];
                    double st = ParseTime(lr[0]);
                    double en = ParseTime(rightToken);
                    if (st < 0 || en < 0) continue;
                    if (en <= st) en = st + 2.0;

                    StringBuilder bodySb = new StringBuilder();
                    for (int l = arrowIdx + 1; l < cleanLines.Count; l++)
                    {
                        if (bodySb.Length > 0) bodySb.Append(' ');
                        bodySb.Append(cleanLines[l]);
                    }
                    string txt = CleanText(bodySb.ToString());
                    if (txt.Length == 0) continue;

                    SubtitleCueItem item = new SubtitleCueItem();
                    item.Index = list.Count + 1;
                    item.StartSec = Math.Round(st, 3);
                    item.EndSec = Math.Round(en, 3);
                    item.StartText = FormatShortTime(st);
                    item.EndText = FormatShortTime(en);
                    item.Text = txt;
                    item.Gloss = engine.Translate(txt);
                    list.Add(item);
                }
                return list;
            }

            double cursor = 0.0;
            string[] rawLines = norm.Split('\n');
            for (int i = 0; i < rawLines.Length; i++)
            {
                string txt = CleanText(rawLines[i]);
                if (txt.Length == 0) continue;
                int wc = Math.Max(1, txt.Split(' ').Length);
                double dur = Math.Max(2.2, Math.Round(wc * 0.55, 2));
                SubtitleCueItem item = new SubtitleCueItem();
                item.Index = list.Count + 1;
                item.StartSec = Math.Round(cursor, 3);
                item.EndSec = Math.Round(cursor + dur, 3);
                item.StartText = FormatShortTime(item.StartSec);
                item.EndText = FormatShortTime(item.EndSec);
                item.Text = txt;
                item.Gloss = engine.Translate(txt);
                list.Add(item);
                cursor += dur + 0.2;
            }
            return list;
        }

        private static double ParseAssTime(string ts)
        {
            string[] p = ts.Trim().Split(':');
            if (p.Length != 3) return 0.0;
            int h; int m; double s;
            if (!int.TryParse(p[0], out h)) h = 0;
            if (!int.TryParse(p[1], out m)) m = 0;
            if (!double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out s)) s = 0;
            return h * 3600.0 + m * 60.0 + s;
        }

        public static string WriteSrt(IList<SubtitleCueItem> cues, bool useGloss)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < cues.Count; i++)
            {
                SubtitleCueItem c = cues[i];
                sb.Append(i + 1).Append("\r\n");
                sb.Append(FormatSrtTime(c.StartSec)).Append(" --> ").Append(FormatSrtTime(c.EndSec)).Append("\r\n");
                sb.Append(useGloss ? (string.IsNullOrWhiteSpace(c.Gloss) ? c.Text.ToUpperInvariant() : c.Gloss) : c.Text).Append("\r\n\r\n");
            }
            return sb.ToString();
        }
    }

    public class MainForm : Form
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private readonly string _appRoot;
        private readonly string _unityDir;
        private readonly string _bundlesDir;
        private readonly string _recorderHtmlPath;
        private readonly LibrasGlossEngine _glossEngine;

        private TcpListener _server;
        private int _serverPort;
        private volatile bool _runningServer = true;

        private string _currentSrtPath = "";
        private string _currentVideoPath = "";
        private double _videoDuration = 0.0;
        private string _lastGeneratedMainOutput = "";
        private string _lastGeneratedJanelaMp4 = "";
        private string _lastGeneratedSrt = "";

        private volatile string _activeJobJson = "{}";
        private volatile string _pendingOutputFolder = "";
        private volatile string _pendingBaseName = "legenda";
        private volatile string _pendingBgMode = "dark";
        private volatile string _pendingPosition = "bottom-right";
        private double _pendingScale = 0.34;
        private volatile int _pendingFps = 24;
        private volatile bool _pendingMergeVideo = true;

        private TextBox _txtSrtPath;
        private TextBox _txtVideoPath;
        private TextBox _txtOutputDir;
        private ComboBox _cmbAvatar;
        private ComboBox _cmbSpeed;
        private ComboBox _cmbBg;
        private ComboBox _cmbCaption;
        private ComboBox _cmbPosition;
        private ComboBox _cmbScale;
        private CheckBox _chkMergeVideo;
        private DataGridView _gridCues;
        private BindingList<SubtitleCueItem> _cuesList = new BindingList<SubtitleCueItem>();
        private Label _lblSummary;
        private Label _lblStatus;
        private ProgressBar _progressBar;
        private Button _btnConvert3D;
        private Button _btnConvertFast;
        private Button _btnOpenFolder;
        private Button _btnPlayVlc;

        private static readonly Color BgDark = Color.FromArgb(11, 17, 32);
        private static readonly Color CardDark = Color.FromArgb(20, 29, 47);
        private static readonly Color InputDark = Color.FromArgb(30, 41, 59);
        private static readonly Color BorderColor = Color.FromArgb(51, 65, 85);
        private static readonly Color TextPrimary = Color.FromArgb(248, 250, 252);
        private static readonly Color TextMuted = Color.FromArgb(148, 163, 184);
        private static readonly Color AccentBlue = Color.FromArgb(56, 189, 248);
        private static readonly Color AccentGreen = Color.FromArgb(34, 197, 94);
        private static readonly Color AccentAmber = Color.FromArgb(245, 158, 11);

        public MainForm()
        {
            _appRoot = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            _unityDir = Directory.Exists(Path.Combine(_appRoot, "unity"))
                ? Path.Combine(_appRoot, "unity")
                : Path.Combine(_appRoot, "web_local", "unity");
            _bundlesDir = Path.Combine(_appRoot, "local_cache", "bundles");
            _recorderHtmlPath = File.Exists(Path.Combine(_appRoot, "studio_recorder.html"))
                ? Path.Combine(_appRoot, "studio_recorder.html")
                : Path.Combine(_appRoot, "desktop_app", "studio_recorder.html");
            Directory.CreateDirectory(_bundlesDir);

            string signsFile = Path.Combine(_appRoot, "local_cache", "vlibras_signs.txt");
            _glossEngine = new LibrasGlossEngine(signsFile);

            StartEmbeddedServer();
            BuildUi();
        }

        private void BuildUi()
        {
            this.Text = string.Format("VLibras_Adaptor — Conversor Local SRT & Vídeo para Janela de Libras (.MP4) [{0} sinais VLibras]", _glossEngine.SignCount);
            this.Size = new Size(1060, 760);
            this.MinimumSize = new Size(940, 680);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = BgDark;
            this.ForeColor = TextPrimary;
            this.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            this.AllowDrop = true;
            this.DragEnter += OnFormDragEnter;
            this.DragDrop += OnFormDragDrop;

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(14);
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 168f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 116f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 118f));
            this.Controls.Add(root);

            // ================= BLOCO 1: ENTRADA SRT & VÍDEO =================
            Panel card1 = CreateCardPanel();
            root.Controls.Add(card1, 0, 0);

            Label t1 = CreateSectionLabel("1. SELECIONE A LEGENDA (.SRT) E/OU O VÍDEO (Ou arraste os arquivos para esta janela)", 12, 10);
            card1.Controls.Add(t1);

            Label lSrt = CreateMutedLabel("Legenda (.srt, .vtt, .ass):", 14, 40, 175);
            _txtSrtPath = CreateInputBox(192, 37, 535);
            _txtSrtPath.ReadOnly = true;
            _txtSrtPath.Text = "(Clique em 'Escolher SRT...' ou arraste seu arquivo .srt aqui)";
            Button btnPickSrt = CreateStyledButton("📂 Escolher SRT...", 736, 35, 145, 29, AccentBlue, Color.FromArgb(8, 47, 73));
            btnPickSrt.Click += delegate { PickSrtFile(); };
            Button btnPasteSrt = CreateStyledButton("📋 Colar Texto", 888, 35, 122, 29, InputDark, TextPrimary);
            btnPasteSrt.Click += delegate { OpenPasteDialog(); };
            card1.Controls.AddRange(new Control[] { lSrt, _txtSrtPath, btnPickSrt, btnPasteSrt });

            Label lVid = CreateMutedLabel("Vídeo opcional (.mp4/.mkv):", 14, 76, 175);
            _txtVideoPath = CreateInputBox(192, 73, 535);
            _txtVideoPath.ReadOnly = true;
            _txtVideoPath.Text = "(Opcional — selecione se quiser juntar a Janela de Libras no vídeo ou transcrever com Whisper)";
            Button btnPickVid = CreateStyledButton("🎬 Escolher Vídeo...", 736, 71, 145, 29, InputDark, TextPrimary);
            btnPickVid.Click += delegate { PickVideoFile(); };
            Button btnClearVid = CreateStyledButton("✕ Limpar", 888, 71, 122, 29, InputDark, TextMuted);
            btnClearVid.Click += delegate { ClearVideoFile(); };
            card1.Controls.AddRange(new Control[] { lVid, _txtVideoPath, btnPickVid, btnClearVid });

            Label lOut = CreateMutedLabel("Salvar vídeos gerados em:", 14, 112, 175);
            _txtOutputDir = CreateInputBox(192, 109, 689);
            _txtOutputDir.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "VLibras_Adaptor");
            Button btnPickOut = CreateStyledButton("📁 Pasta...", 888, 107, 122, 29, InputDark, TextPrimary);
            btnPickOut.Click += delegate { PickOutputFolder(); };
            card1.Controls.AddRange(new Control[] { lOut, _txtOutputDir, btnPickOut });

            // ================= BLOCO 2: CONFIGURAÇÕES DA JANELA DE LIBRAS =================
            Panel card2 = CreateCardPanel();
            root.Controls.Add(card2, 0, 1);

            card2.Controls.Add(CreateSectionLabel("2. PERSONALIZE A JANELA DE LIBRAS", 12, 8));

            card2.Controls.Add(CreateMutedLabel("Avatar 3D:", 14, 36, 80));
            _cmbAvatar = CreateCombo(14, 55, 130, new string[] { "Ícaro (Padrão)", "Hosana", "Guga" }, 0);

            card2.Controls.Add(CreateMutedLabel("Velocidade:", 156, 36, 95));
            _cmbSpeed = CreateCombo(156, 55, 130, new string[] { "1.0x (Normal)", "1.25x (Fluida)", "1.5x (Rápida)", "1.75x (Turbo)" }, 1);

            card2.Controls.Add(CreateMutedLabel("Fundo da Janela:", 298, 36, 150));
            _cmbBg = CreateCombo(298, 55, 205, new string[]
            {
                "Quadro Escuro ABNT (#101827)",
                "Chroma Key Verde (Avatar Transparente)",
                "Quadro Claro (#F8FAFC)"
            }, 0);

            card2.Controls.Add(CreateMutedLabel("Legenda na Janela:", 515, 36, 145));
            _cmbCaption = CreateCombo(515, 55, 175, new string[]
            {
                "Português + Glosa",
                "Apenas Português",
                "Sem Texto (Só Avatar)"
            }, 0);

            card2.Controls.Add(CreateMutedLabel("Posição no Vídeo:", 702, 36, 140));
            _cmbPosition = CreateCombo(702, 55, 155, new string[]
            {
                "Inferior Direito",
                "Inferior Esquerdo",
                "Superior Direito",
                "Superior Esquerdo"
            }, 0);

            card2.Controls.Add(CreateMutedLabel("Tamanho PiP:", 868, 36, 130));
            _cmbScale = CreateCombo(868, 55, 140, new string[]
            {
                "34% (ABNT)",
                "26% (Compacto)",
                "42% (Grande)"
            }, 0);

            _chkMergeVideo = new CheckBox();
            _chkMergeVideo.Text = "Quando houver vídeo selecionado, gerar também o vídeo completo já com a Janela de Libras embutida (.MP4 pronto p/ VLC)";
            _chkMergeVideo.Checked = true;
            _chkMergeVideo.ForeColor = TextMuted;
            _chkMergeVideo.Font = new Font("Segoe UI", 8.5f);
            _chkMergeVideo.AutoSize = true;
            _chkMergeVideo.Location = new Point(14, 86);
            card2.Controls.Add(_chkMergeVideo);

            card2.Controls.AddRange(new Control[] { _cmbAvatar, _cmbSpeed, _cmbBg, _cmbCaption, _cmbPosition, _cmbScale });

            // ================= BLOCO 3: TABELA EDITÁVEL SRT + GLOSA LIBRAS =================
            Panel card3 = CreateCardPanel();
            root.Controls.Add(card3, 0, 2);

            _lblSummary = CreateSectionLabel("3. REVISÃO DAS LEGENDAS & GLOSA LIBRAS (Você pode editar qualquer linha clicando na tabela)", 12, 8);
            _lblSummary.AutoSize = true;
            card3.Controls.Add(_lblSummary);

            _gridCues = new DataGridView();
            _gridCues.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _gridCues.Location = new Point(12, 34);
            _gridCues.Size = new Size(card3.Width - 24, card3.Height - 46);
            _gridCues.BackgroundColor = Color.FromArgb(15, 23, 42);
            _gridCues.BorderStyle = BorderStyle.FixedSingle;
            _gridCues.GridColor = BorderColor;
            _gridCues.EnableHeadersVisualStyles = false;
            _gridCues.AutoGenerateColumns = false;
            _gridCues.AllowUserToAddRows = false;
            _gridCues.RowHeadersVisible = false;
            _gridCues.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _gridCues.ColumnHeadersDefaultCellStyle.BackColor = InputDark;
            _gridCues.ColumnHeadersDefaultCellStyle.ForeColor = AccentBlue;
            _gridCues.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            _gridCues.ColumnHeadersHeight = 30;
            _gridCues.DefaultCellStyle.BackColor = Color.FromArgb(15, 23, 42);
            _gridCues.DefaultCellStyle.ForeColor = TextPrimary;
            _gridCues.DefaultCellStyle.SelectionBackColor = Color.FromArgb(30, 58, 95);
            _gridCues.DefaultCellStyle.SelectionForeColor = Color.White;
            _gridCues.RowTemplate.Height = 27;

            DataGridViewTextBoxColumn colIdx = new DataGridViewTextBoxColumn();
            colIdx.DataPropertyName = "Index";
            colIdx.HeaderText = "#";
            colIdx.Width = 45;
            colIdx.ReadOnly = true;

            DataGridViewTextBoxColumn colStart = new DataGridViewTextBoxColumn();
            colStart.DataPropertyName = "StartText";
            colStart.HeaderText = "Início";
            colStart.Width = 80;
            colStart.ReadOnly = true;

            DataGridViewTextBoxColumn colEnd = new DataGridViewTextBoxColumn();
            colEnd.DataPropertyName = "EndText";
            colEnd.HeaderText = "Fim";
            colEnd.Width = 80;
            colEnd.ReadOnly = true;

            DataGridViewTextBoxColumn colText = new DataGridViewTextBoxColumn();
            colText.DataPropertyName = "Text";
            colText.HeaderText = "Legenda (Português — Editável)";
            colText.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            colText.FillWeight = 50f;

            DataGridViewTextBoxColumn colGloss = new DataGridViewTextBoxColumn();
            colGloss.DataPropertyName = "Gloss";
            colGloss.HeaderText = "Glosa VLibras (Sinais 3D — Editável)";
            colGloss.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            colGloss.FillWeight = 50f;

            _gridCues.Columns.AddRange(new DataGridViewColumn[] { colIdx, colStart, colEnd, colText, colGloss });
            _gridCues.DataSource = _cuesList;
            _gridCues.CellEndEdit += OnGridCellEndEdit;
            card3.Controls.Add(_gridCues);

            // ================= BLOCO 4: AÇÃO DE CONVERSÃO & BARRA DE PROGRESSO =================
            Panel card4 = CreateCardPanel();
            root.Controls.Add(card4, 0, 3);

            _btnConvert3D = CreateStyledButton("🎬 GERAR VÍDEO 3D JANELA DE LIBRAS (.MP4)", 14, 12, 340, 42, AccentGreen, Color.FromArgb(5, 46, 22));
            _btnConvert3D.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            _btnConvert3D.Click += delegate { StartConversion(true); };

            _btnConvertFast = CreateStyledButton("⚡ Modo Rápido Glosa (1s)", 362, 12, 205, 42, AccentAmber, Color.FromArgb(69, 26, 3));
            _btnConvertFast.Click += delegate { StartConversion(false); };

            Button btnShowCode = CreateStyledButton("</> Ver Código Usado", 575, 12, 162, 42, InputDark, AccentBlue);
            btnShowCode.Click += delegate { OpenCodeInspectorDialog(); };

            _btnOpenFolder = CreateStyledButton("📂 Abrir Pasta", 745, 12, 128, 42, InputDark, TextPrimary);
            _btnOpenFolder.Enabled = false;
            _btnOpenFolder.Click += delegate { OpenOutputInExplorer(); };

            _btnPlayVlc = CreateStyledButton("▶ Abrir no VLC", 881, 12, 130, 42, AccentBlue, Color.FromArgb(8, 47, 73));
            _btnPlayVlc.Enabled = false;
            _btnPlayVlc.Click += delegate { PlayInVlc(); };

            _progressBar = new ProgressBar();
            _progressBar.Location = new Point(14, 63);
            _progressBar.Size = new Size(996, 14);
            _progressBar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _progressBar.Minimum = 0;
            _progressBar.Maximum = 100;

            _lblStatus = new Label();
            _lblStatus.Location = new Point(14, 82);
            _lblStatus.Size = new Size(996, 22);
            _lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lblStatus.ForeColor = TextPrimary;
            _lblStatus.Text = string.Format("Pronto! Motor local ativo em 127.0.0.1:{0}. Selecione um arquivo .SRT (ou Vídeo) para começar.", _serverPort);

            card4.Controls.AddRange(new Control[]
            {
                _btnConvert3D, _btnConvertFast, btnShowCode, _btnOpenFolder, _btnPlayVlc, _progressBar, _lblStatus
            });
        }

        private Panel CreateCardPanel()
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Fill;
            p.Margin = new Padding(0, 0, 0, 8);
            p.BackColor = CardDark;
            p.BorderStyle = BorderStyle.FixedSingle;
            return p;
        }

        private Label CreateSectionLabel(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.Location = new Point(x, y);
            l.AutoSize = true;
            l.ForeColor = AccentBlue;
            l.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            return l;
        }

        private Label CreateMutedLabel(string text, int x, int y, int w)
        {
            Label l = new Label();
            l.Text = text;
            l.Location = new Point(x, y);
            l.Size = new Size(w, 20);
            l.ForeColor = TextMuted;
            l.Font = new Font("Segoe UI", 9f);
            return l;
        }

        private TextBox CreateInputBox(int x, int y, int w)
        {
            TextBox t = new TextBox();
            t.Location = new Point(x, y);
            t.Size = new Size(w, 25);
            t.BackColor = InputDark;
            t.ForeColor = TextPrimary;
            t.BorderStyle = BorderStyle.FixedSingle;
            return t;
        }

        private ComboBox CreateCombo(int x, int y, int w, string[] items, int selectedIdx)
        {
            ComboBox c = new ComboBox();
            c.Location = new Point(x, y);
            c.Size = new Size(w, 26);
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.BackColor = InputDark;
            c.ForeColor = TextPrimary;
            c.FlatStyle = FlatStyle.Flat;
            c.Items.AddRange(items);
            c.SelectedIndex = selectedIdx;
            return c;
        }

        private Button CreateStyledButton(string text, int x, int y, int w, int h, Color bg, Color fg)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.BackColor = bg;
            b.ForeColor = fg;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = BorderColor;
            b.FlatAppearance.BorderSize = 1;
            b.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            b.Cursor = Cursors.Hand;
            return b;
        }

        private void OnGridCellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _cuesList.Count) return;
            SubtitleCueItem item = _cuesList[e.RowIndex];
            if (e.ColumnIndex == 3)
            {
                item.Gloss = _glossEngine.Translate(item.Text);
                _gridCues.InvalidateRow(e.RowIndex);
            }
            else if (e.ColumnIndex == 4 && item.Gloss != null)
            {
                item.Gloss = item.Gloss.Trim().ToUpperInvariant();
                _gridCues.InvalidateRow(e.RowIndex);
            }
        }

        private void OnFormDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        private void OnFormDragDrop(object sender, DragEventArgs e)
        {
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return;
            for (int i = 0; i < files.Length; i++)
            {
                string ext = Path.GetExtension(files[i]).ToLowerInvariant();
                if (ext == ".srt" || ext == ".vtt" || ext == ".ass" || ext == ".ssa" || ext == ".txt")
                {
                    LoadSubtitleFile(files[i]);
                }
                else if (ext == ".mp4" || ext == ".mkv" || ext == ".webm" || ext == ".avi" || ext == ".mov" || ext == ".mp3" || ext == ".wav")
                {
                    SetVideoFile(files[i]);
                }
            }
        }

        private void PickSrtFile()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Selecionar Arquivo de Legenda (.SRT, .VTT, .ASS, .TXT)";
                dlg.Filter = "Arquivos de Legenda (*.srt;*.vtt;*.ass;*.ssa;*.txt)|*.srt;*.vtt;*.ass;*.ssa;*.txt|Todos os arquivos (*.*)|*.*";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    LoadSubtitleFile(dlg.FileName);
                }
            }
        }

        private void OpenPasteDialog()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = "Colar Legenda (.SRT) ou Texto em Português";
                dlg.Size = new Size(620, 440);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = CardDark;
                dlg.ForeColor = TextPrimary;

                TextBox box = new TextBox();
                box.Multiline = true;
                box.ScrollBars = ScrollBars.Vertical;
                box.Dock = DockStyle.Top;
                box.Height = 335;
                box.BackColor = InputDark;
                box.ForeColor = TextPrimary;
                box.Font = new Font("Consolas", 9.5f);
                box.Text = "1\r\n00:00:00,400 --> 00:00:03,600\r\nOlá! Seja bem-vindo à janela de Libras local.\r\n\r\n2\r\n00:00:03,900 --> 00:00:07,500\r\nEste vídeo pode ser aberto direto no VLC Media Player.";

                Button ok = CreateStyledButton("Carregar Texto / SRT", 410, 348, 180, 38, AccentBlue, Color.FromArgb(8, 47, 73));
                ok.Click += delegate
                {
                    string content = box.Text;
                    string ext = content.IndexOf("-->", StringComparison.Ordinal) >= 0 ? ".srt" : ".txt";
                    List<SubtitleCueItem> parsed = SubtitleParser.Parse(content, ext, _glossEngine);
                    if (parsed.Count == 0)
                    {
                        MessageBox.Show(dlg, "Nenhuma linha válida encontrada.", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    _currentSrtPath = "";
                    _txtSrtPath.Text = "(Legenda colada manualmente)";
                    PopulateCues(parsed);
                    dlg.DialogResult = DialogResult.OK;
                    dlg.Close();
                };

                dlg.Controls.Add(box);
                dlg.Controls.Add(ok);
                dlg.ShowDialog(this);
            }
        }

        private void LoadSubtitleFile(string path)
        {
            try
            {
                string content = SubtitleParser.ReadTextSmart(path);
                List<SubtitleCueItem> parsed = SubtitleParser.Parse(content, Path.GetExtension(path), _glossEngine);
                if (parsed.Count == 0)
                {
                    MessageBox.Show(this, "O arquivo selecionado não contém trechos de legenda válidos.", "Legenda vazia", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                _currentSrtPath = path;
                _txtSrtPath.Text = path;
                string baseDir = Path.GetDirectoryName(path);
                string baseName = Path.GetFileNameWithoutExtension(path);
                _txtOutputDir.Text = Path.Combine(baseDir, "Libras_" + baseName);

                // Se existir um vídeo com o mesmo nome na mesma pasta, sugere automaticamente!
                if (string.IsNullOrEmpty(_currentVideoPath))
                {
                    string[] exts = new string[] { ".mp4", ".mkv", ".webm", ".avi", ".mov" };
                    for (int i = 0; i < exts.Length; i++)
                    {
                        string candidateVid = Path.Combine(baseDir, baseName + exts[i]);
                        if (File.Exists(candidateVid))
                        {
                            SetVideoFile(candidateVid);
                            break;
                        }
                    }
                }
                PopulateCues(parsed);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Erro ao ler legenda: " + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void PopulateCues(List<SubtitleCueItem> items)
        {
            _cuesList.RaiseListChangedEvents = false;
            _cuesList.Clear();
            double maxEnd = 0;
            for (int i = 0; i < items.Count; i++)
            {
                _cuesList.Add(items[i]);
                if (items[i].EndSec > maxEnd) maxEnd = items[i].EndSec;
            }
            _cuesList.RaiseListChangedEvents = true;
            _cuesList.ResetBindings();

            _lblSummary.Text = string.Format(
                "3. REVISÃO DAS LEGENDAS & GLOSA LIBRAS — {0} trechos carregados (Duração: {1})",
                items.Count, SubtitleParser.FormatShortTime(Math.Max(maxEnd, _videoDuration)));
            _lblStatus.Text = string.Format("Legenda pronta ({0} trechos). Clique no botão verde para gerar o vídeo .MP4 da Janela de Libras!", items.Count);
        }

        private void PickVideoFile()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Selecionar Vídeo ou Áudio (.MP4, .MKV, .WEBM, .AVI, .MP3, .WAV)";
                dlg.Filter = "Vídeos e Áudios (*.mp4;*.mkv;*.webm;*.avi;*.mov;*.mp3;*.wav)|*.mp4;*.mkv;*.webm;*.avi;*.mov;*.mp3;*.wav|Todos os arquivos (*.*)|*.*";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    SetVideoFile(dlg.FileName);
                }
            }
        }

        private void SetVideoFile(string path)
        {
            _currentVideoPath = path;
            _txtVideoPath.Text = path;
            _videoDuration = ProbeDuration(path);
            string baseDir = Path.GetDirectoryName(path);
            string baseName = Path.GetFileNameWithoutExtension(path);

            if (string.IsNullOrEmpty(_currentSrtPath) && _cuesList.Count == 0)
            {
                _txtOutputDir.Text = Path.Combine(baseDir, "Libras_" + baseName);
                string sameSrt = Path.Combine(baseDir, baseName + ".srt");
                if (File.Exists(sameSrt))
                {
                    LoadSubtitleFile(sameSrt);
                    return;
                }
                _lblStatus.Text = "Vídeo selecionado sem SRT: ao clicar em Converter, o Whisper Local (INT8) criará a legenda automaticamente.";
            }
        }

        private void ClearVideoFile()
        {
            _currentVideoPath = "";
            _videoDuration = 0.0;
            _txtVideoPath.Text = "(Opcional — selecione se quiser juntar a Janela de Libras no vídeo)";
        }

        private void PickOutputFolder()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Escolha a pasta onde salvar os vídeos .MP4 da Janela de Libras";
                dlg.SelectedPath = _txtOutputDir.Text;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtOutputDir.Text = dlg.SelectedPath;
                }
            }
        }

        private readonly List<string> _executedCommandsLog = new List<string>();

        private string ResolveMediaTool(string toolBaseName)
        {
            string exeName = toolBaseName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? toolBaseName
                : toolBaseName + ".exe";
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string userProf = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] candidates = new string[]
            {
                Path.Combine(_appRoot, "bin", exeName),
                Path.Combine(_appRoot, exeName),
                Path.Combine(localApp, "Microsoft", "WinGet", "Links", exeName),
                Path.Combine(userProf, "scoop", "shims", exeName),
                Path.Combine(@"C:\ffmpeg\bin", exeName),
                Path.Combine(@"C:\ProgramData\chocolatey\bin", exeName)
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i]))
                    return candidates[i];
            }
            return toolBaseName;
        }

        private bool CheckFfmpegAvailable()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(ResolveMediaTool("ffmpeg"), "-version");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi))
                {
                    p.StandardOutput.ReadToEnd();
                    p.WaitForExit(4000);
                    return p.ExitCode == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private double ProbeDuration(string mediaPath)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(ResolveMediaTool("ffprobe"),
                    string.Format("-v error -show_entries format=duration -of default=noprint_wrappers=1:nokey=1 \"{0}\"", mediaPath));
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi))
                {
                    string outStr = p.StandardOutput.ReadToEnd().Trim();
                    p.WaitForExit(5000);
                    double d;
                    if (double.TryParse(outStr, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d > 0)
                        return d;
                }
            }
            catch { }
            return 0.0;
        }

        private void SetBusyState(bool busy, string statusText, int pct)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(delegate { SetBusyState(busy, statusText, pct); }));
                return;
            }
            _btnConvert3D.Enabled = !busy;
            _btnConvertFast.Enabled = !busy;
            if (pct >= 0 && pct <= 100) _progressBar.Value = pct;
            if (!string.IsNullOrEmpty(statusText)) _lblStatus.Text = statusText;
        }

        private void StartConversion(bool use3DAvatar)
        {
            _gridCues.EndEdit();

            if (_cuesList.Count == 0 && string.IsNullOrEmpty(_currentVideoPath))
            {
                MessageBox.Show(this,
                    "Selecione primeiro um arquivo de legenda (.SRT / .VTT / .ASS) ou um arquivo de vídeo!",
                    "Selecione a entrada", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string outFolder = _txtOutputDir.Text.Trim();
            if (string.IsNullOrEmpty(outFolder))
                outFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "VLibras_Adaptor");
            Directory.CreateDirectory(outFolder);

            string baseName = "legenda";
            if (!string.IsNullOrEmpty(_currentVideoPath))
                baseName = Path.GetFileNameWithoutExtension(_currentVideoPath);
            else if (!string.IsNullOrEmpty(_currentSrtPath))
                baseName = Path.GetFileNameWithoutExtension(_currentSrtPath);

            string avatar = _cmbAvatar.SelectedIndex == 1 ? "hosana" : (_cmbAvatar.SelectedIndex == 2 ? "guga" : "icaro");
            double[] speeds = new double[] { 1.0, 1.25, 1.5, 1.75 };
            double speed = speeds[Math.Max(0, _cmbSpeed.SelectedIndex)];
            string bgMode = _cmbBg.SelectedIndex == 1 ? "chroma" : (_cmbBg.SelectedIndex == 2 ? "light" : "dark");
            string capMode = _cmbCaption.SelectedIndex == 1 ? "pt" : (_cmbCaption.SelectedIndex == 2 ? "none" : "both");
            string[] posVals = new string[] { "bottom-right", "bottom-left", "top-right", "top-left" };
            string pos = posVals[Math.Max(0, _cmbPosition.SelectedIndex)];
            double[] scales = new double[] { 0.34, 0.26, 0.42 };
            double scale = scales[Math.Max(0, _cmbScale.SelectedIndex)];
            bool mergeVideo = _chkMergeVideo.Checked && !string.IsNullOrEmpty(_currentVideoPath) && File.Exists(_currentVideoPath);

            _pendingOutputFolder = outFolder;
            _pendingBaseName = baseName;
            _pendingBgMode = bgMode;
            _pendingPosition = pos;
            _pendingScale = scale;
            _pendingFps = 24;
            _pendingMergeVideo = mergeVideo;

            if (!CheckFfmpegAvailable())
            {
                string installerBat = Path.Combine(_appRoot, "INSTALAR_E_USAR_WINDOWS.bat");
                DialogResult ans = MessageBox.Show(this,
                    "O componente de vídeo FFmpeg ainda não foi encontrado neste computador.\r\n\r\n" +
                    "Deseja executar o instalador automático ('INSTALAR_E_USAR_WINDOWS.bat') para baixar e configurar o FFmpeg sozinho agora?",
                    "Configurar FFmpeg Automaticamente",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (ans == DialogResult.Yes && File.Exists(installerBat))
                {
                    Process.Start(installerBat);
                }
                return;
            }

            SetBusyState(true, "Preparando conversão...", 5);

            Thread worker = new Thread(delegate()
            {
                try
                {
                    // Se o usuário selecionou apenas um Vídeo sem SRT, aciona o Whisper Local (INT8) automaticamente!
                    if (_cuesList.Count == 0 && !string.IsNullOrEmpty(_currentVideoPath))
                    {
                        SetBusyState(true, "Transcrevendo áudio do vídeo localmente com Whisper INT8...", 12);
                        string autoSrt = RunWhisperViaWsl(_currentVideoPath, outFolder, baseName);
                        string srtContent = SubtitleParser.ReadTextSmart(autoSrt);
                        List<SubtitleCueItem> whisperCues = SubtitleParser.Parse(srtContent, ".srt", _glossEngine);
                        if (whisperCues.Count == 0)
                            throw new Exception("O Whisper não detectou falas no áudio do vídeo.");

                        this.Invoke(new Action(delegate { PopulateCues(whisperCues); }));
                    }

                    List<SubtitleCueItem> snapshot = new List<SubtitleCueItem>(_cuesList);
                    string savedSrt = Path.Combine(outFolder, baseName + ".srt");
                    string savedGlossSrt = Path.Combine(outFolder, baseName + "_glosa_libras.srt");
                    File.WriteAllText(savedSrt, SubtitleParser.WriteSrt(snapshot, false), new UTF8Encoding(false));
                    File.WriteAllText(savedGlossSrt, SubtitleParser.WriteSrt(snapshot, true), new UTF8Encoding(false));
                    _lastGeneratedSrt = savedSrt;

                    double maxCueEnd = 1.0;
                    for (int i = 0; i < snapshot.Count; i++)
                        if (snapshot[i].EndSec > maxCueEnd) maxCueEnd = snapshot[i].EndSec;
                    double totalDuration = Math.Max(_videoDuration, maxCueEnd + 0.4);

                    if (!use3DAvatar)
                    {
                        SetBusyState(true, "Gerando vídeo rápido da Janela de Libras via FFmpeg...", 35);
                        string janelaOut = Path.Combine(outFolder, baseName + "_janela_libras.mp4");
                        RenderFastAssWindowMp4(snapshot, janelaOut, totalDuration, bgMode, 20);
                        FinalizeAndMergeOutputs(janelaOut);
                        return;
                    }

                    // Pré-cache paralelo dos bundles 3D UnityFS (~17 KB/sinal)
                    SetBusyState(true, "Verificando cache local dos sinais 3D do VLibras...", 18);
                    PrefetchBundles(snapshot);

                    // Monta JSON da tarefa para o Gravador 3D VLibras (informa se há vídeo fixando o tempo ou se pode usar relógio elástico 100% completo)
                    bool hasSourceVid = !string.IsNullOrEmpty(_currentVideoPath) && File.Exists(_currentVideoPath);
                    _activeJobJson = BuildJobJson(snapshot, totalDuration, avatar, speed, bgMode, capMode, 24, hasSourceVid);

                    SetBusyState(true, "Gravando Avatar 3D VLibras (acompanhe na janela 3D aberta)...", 25);
                    string url = string.Format(CultureInfo.InvariantCulture, "http://127.0.0.1:{0}/recorder", _serverPort);
                    LaunchAppWindow(url);
                }
                catch (Exception ex)
                {
                    SetBusyState(false, "Erro: " + ex.Message, 0);
                    this.BeginInvoke(new Action(delegate
                    {
                        MessageBox.Show(this, "Falha durante a conversão:\r\n" + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }));
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private string RunWhisperViaWsl(string winVideoPath, string winOutFolder, string baseName)
        {
            string pyScript = Path.Combine(_appRoot, "vlibras_adaptor.py");
            if (!File.Exists(pyScript)) pyScript = Path.Combine(_appRoot, "lancap_local.py");

            // 1. Tenta Python local do Windows (.venv\Scripts\python.exe ou python.exe)
            string[] winPyCandidates = new string[]
            {
                Path.Combine(_appRoot, ".venv", "Scripts", "python.exe"),
                "python.exe"
            };
            for (int i = 0; i < winPyCandidates.Length; i++)
            {
                try
                {
                    if (i == 0 && !File.Exists(winPyCandidates[0])) continue;
                    if (!File.Exists(pyScript)) break;
                    string pyArgs = string.Format("\"{0}\" --video \"{1}\" --whisper-model tiny --no-merge -o \"{2}\"",
                        pyScript, winVideoPath, winOutFolder);
                    lock (_executedCommandsLog)
                        _executedCommandsLog.Add(winPyCandidates[i] + " " + pyArgs);
                    ProcessStartInfo wPsi = new ProcessStartInfo(winPyCandidates[i], pyArgs);
                    wPsi.UseShellExecute = false;
                    wPsi.CreateNoWindow = true;
                    wPsi.RedirectStandardError = true;
                    wPsi.RedirectStandardOutput = true;
                    using (Process wp = Process.Start(wPsi))
                    {
                        wp.StandardOutput.ReadToEnd();
                        wp.StandardError.ReadToEnd();
                        wp.WaitForExit();
                        string expWin = Path.Combine(winOutFolder, "legenda.srt");
                        if (wp.ExitCode == 0 && File.Exists(expWin))
                        {
                            string renWin = Path.Combine(winOutFolder, baseName + ".srt");
                            if (!string.Equals(expWin, renWin, StringComparison.OrdinalIgnoreCase))
                            {
                                if (File.Exists(renWin)) File.Delete(renWin);
                                File.Move(expWin, renWin);
                            }
                            return renWin;
                        }
                    }
                }
                catch { }
            }

            // 2. Fallback automático para ambiente WSL caso o usuário use faster-whisper no Linux/WSL
            string wslRoot = ToWslPath(_appRoot);
            string wslVid = ToWslPath(winVideoPath);
            string wslOut = ToWslPath(winOutFolder);
            string cmdArgs = string.Format(
                "-e bash -lc \"if [ -x '{0}/.venv/bin/python' ]; then PY='{0}/.venv/bin/python'; else PY=python3; fi; $PY '{0}/vlibras_adaptor.py' --video '{1}' --whisper-model tiny --no-merge -o '{2}'\"",
                wslRoot, wslVid, wslOut);
            lock (_executedCommandsLog)
                _executedCommandsLog.Add("wsl.exe " + cmdArgs);

            ProcessStartInfo psi = new ProcessStartInfo("wsl.exe", cmdArgs);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardOutput = true;
            using (Process p = Process.Start(psi))
            {
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit();
                string expected = Path.Combine(winOutFolder, "legenda.srt");
                if (File.Exists(expected))
                {
                    string renamed = Path.Combine(winOutFolder, baseName + ".srt");
                    if (!string.Equals(expected, renamed, StringComparison.OrdinalIgnoreCase))
                    {
                        if (File.Exists(renamed)) File.Delete(renamed);
                        File.Move(expected, renamed);
                    }
                    return renamed;
                }
                throw new Exception("Para vídeos SEM arquivo .SRT, instale o Whisper Local (Python) ou selecione um arquivo .SRT pronto. Detalhe: " + stderr);
            }
        }

        private static string ToWslPath(string winPath)
        {
            string full = Path.GetFullPath(winPath).Replace('\\', '/');
            if (full.Length >= 2 && full[1] == ':')
            {
                char drive = char.ToLowerInvariant(full[0]);
                return "/mnt/" + drive + full.Substring(2);
            }
            return full;
        }

        private void LaunchAppWindow(string url)
        {
            string[] browsers = new string[]
            {
                @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe"
            };
            for (int i = 0; i < browsers.Length; i++)
            {
                if (File.Exists(browsers[i]))
                {
                    string userDir = Path.Combine(Path.GetTempPath(), "VLibrasAdaptor3DProfile");
                    string args = string.Format("--app=\"{0}\" --window-size=560,670 --user-data-dir=\"{1}\" --no-first-run --disable-extensions", url, userDir);
                    Process.Start(browsers[i], args);
                    return;
                }
            }
            Process.Start(url);
        }

        private void FinalizeAndMergeOutputs(string janelaMp4Path)
        {
            _lastGeneratedJanelaMp4 = janelaMp4Path;
            _lastGeneratedMainOutput = janelaMp4Path;

            if (_pendingMergeVideo && !string.IsNullOrEmpty(_currentVideoPath) && File.Exists(_currentVideoPath))
            {
                SetBusyState(true, "Mesclando Janela de Libras no vídeo original via FFmpeg...", 88);
                string mergedPath = Path.Combine(_pendingOutputFolder, _pendingBaseName + "_com_janela_libras.mp4");
                MergePipFfmpeg(_currentVideoPath, janelaMp4Path, _lastGeneratedSrt, mergedPath, _pendingPosition, _pendingScale, _pendingBgMode == "chroma");
                _lastGeneratedMainOutput = mergedPath;
            }

            WriteVlcBatHelper(_pendingOutputFolder, Path.GetFileName(janelaMp4Path), Path.GetFileName(_lastGeneratedSrt), _currentVideoPath);

            this.BeginInvoke(new Action(delegate
            {
                _btnConvert3D.Enabled = true;
                _btnConvertFast.Enabled = true;
                _btnOpenFolder.Enabled = true;
                _btnPlayVlc.Enabled = true;
                _progressBar.Value = 100;
                _lblStatus.Text = "✓ CONCLUÍDO! Vídeo salvo em: " + _lastGeneratedMainOutput;
            }));
        }

        private void RunFfmpeg(string arguments)
        {
            string ffExe = ResolveMediaTool("ffmpeg");
            lock (_executedCommandsLog)
            {
                _executedCommandsLog.Add("\"" + ffExe + "\" " + arguments);
            }
            ProcessStartInfo psi = new ProcessStartInfo(ffExe, arguments);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                string err = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0)
                    throw new Exception("FFmpeg erro: " + err);
            }
        }

        private string BuildCodePreviewSummary()
        {
            string ffExe = ResolveMediaTool("ffmpeg");
            string avatar = _cmbAvatar.SelectedIndex == 1 ? "hosana" : (_cmbAvatar.SelectedIndex == 2 ? "guga" : "icaro");
            string bgMode = _cmbBg.SelectedIndex == 1 ? "chroma (#00B140)" : (_cmbBg.SelectedIndex == 2 ? "light (#F8FAFC)" : "dark (#101827)");
            double[] scales = new double[] { 0.34, 0.26, 0.42 };
            double scale = scales[Math.Max(0, _cmbScale.SelectedIndex)];
            string sampleGloss = _cuesList.Count > 0 ? _cuesList[0].Gloss : "OLÁ BEM_VINDO JANELA LIBRAS";
            string sampleVid = !string.IsNullOrEmpty(_currentVideoPath) ? _currentVideoPath : "meu_video.mp4";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("// ==========================================================================");
            sb.AppendLine("// 1. COMANDOS E PIPELINE ATIVOS NA SUA CONFIGURAÇÃO ATUAL (VLibras_Adaptor)");
            sb.AppendLine("// ==========================================================================");
            sb.AppendLine();
            sb.AppendLine("// [A] Ponte JavaScript -> Motor 3D Oficial VLibras (Unity WebGL Local):");
            sb.AppendLine("unityWindow.postMessage({ type: \"unity\", object: \"PlayerManager\", method: \"setBaseUrl\", params: \"http://127.0.0.1:" + _serverPort + "/api/bundles/\" }, \"*\");");
            sb.AppendLine("unityWindow.postMessage({ type: \"unity\", object: \"PlayerManager\", method: \"Change\", params: \"" + avatar + "\" }, \"*\");");
            sb.AppendLine("unityWindow.postMessage({ type: \"unity\", object: \"PlayerManager\", method: \"playNow\", params: \"" + sampleGloss + "\" }, \"*\");");
            sb.AppendLine();
            sb.AppendLine("// [B] Captura de Vídeo do Framebuffer WebGL (preserveDrawingBuffer = true) -> H.264 MP4:");
            sb.AppendLine(string.Format("\"{0}\" -y -i \"_temp_capture.webm\" -vf \"fps=24,scale=trunc(iw/2)*2:trunc(ih/2)*2\" -c:v libx264 -preset veryfast -crf 23 -pix_fmt yuv420p -an -movflags +faststart \"janela_libras.mp4\"", ffExe));
            sb.AppendLine();
            sb.AppendLine("// [C] Mesclagem Picture-in-Picture / Chroma Key (" + bgMode + ") + Faixa .SRT p/ VLC:");
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "\"{0}\" -y -i \"{1}\" -i \"janela_libras.mp4\" -i \"legenda.srt\" -filter_complex \"[1:v][0:v]scale2ref=w=-2:h=ih*{2:0.00}[pip_s][base];[base][pip_s]overlay=W-w-20:H-h-20:eof_action=pass[vout]\" -map \"[vout]\" -map 0:a? -map 2:0 -c:s mov_text -c:v libx264 -preset veryfast -pix_fmt yuv420p -c:a copy \"video_com_janela_libras.mp4\"",
                ffExe, sampleVid, scale));
            sb.AppendLine();
            sb.AppendLine("// [D] Comando de Sincronização Instantânea no VLC Media Player (Sem Recodificar o Filme):");
            sb.AppendLine(string.Format("vlc.exe \"{0}\" --input-slave=\"janela_libras.mp4\" --sub-file=\"legenda.srt\"", sampleVid));

            lock (_executedCommandsLog)
            {
                if (_executedCommandsLog.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("// ==========================================================================");
                    sb.AppendLine("// 2. HISTÓRICO REAL DE COMANDOS EXECUTADOS NESTA SESSÃO:");
                    sb.AppendLine("// ==========================================================================");
                    for (int i = 0; i < _executedCommandsLog.Count; i++)
                    {
                        sb.AppendLine("[" + (i + 1) + "] " + _executedCommandsLog[i]);
                    }
                }
            }
            return sb.ToString();
        }

        private void OpenCodeInspectorDialog()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = "VLibras_Adaptor — Código-Fonte & Comandos Usados (100% Código Aberto)";
                dlg.Size = new Size(940, 650);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = BgDark;
                dlg.ForeColor = TextPrimary;
                dlg.Font = new Font("Segoe UI", 9.5f);

                Panel topBar = new Panel();
                topBar.Dock = DockStyle.Top;
                topBar.Height = 48;
                topBar.BackColor = CardDark;
                topBar.Padding = new Padding(10);

                ComboBox cmbFiles = new ComboBox();
                cmbFiles.Location = new Point(12, 10);
                cmbFiles.Size = new Size(470, 28);
                cmbFiles.DropDownStyle = ComboBoxStyle.DropDownList;
                cmbFiles.BackColor = InputDark;
                cmbFiles.ForeColor = TextPrimary;

                string[] labels = new string[]
                {
                    "1. Comandos Executados (FFmpeg / WebGL / VLC) na Configuração Atual",
                    "2. Manual: Guia Fácil do Usuário (docs\\GUIA_DO_USUARIO.md)",
                    "3. Manual: Guia Fácil de Modificação & API 3D (docs\\GUIA_DE_MODIFICACAO.md)",
                    "4. Código C# Nativo do Aplicativo (desktop_app\\VLibrasAdaptor.cs)",
                    "5. Código HTML5/JS do Gravador 3D VLibras (desktop_app\\studio_recorder.html)",
                    "6. Código Python Compilador de Glosa 22.498 Sinais (util\\libras_gloss.py)",
                    "7. Código Python Servidor & Whisper INT8 (vlibras_adaptor.py)",
                    "8. Script Instalador Automático Windows (INSTALAR_E_USAR_WINDOWS.bat)"
                };
                string[] relPaths = new string[]
                {
                    "",
                    Path.Combine(_appRoot, "docs", "GUIA_DO_USUARIO.md"),
                    Path.Combine(_appRoot, "docs", "GUIA_DE_MODIFICACAO.md"),
                    Path.Combine(_appRoot, "desktop_app", "VLibrasAdaptor.cs"),
                    _recorderHtmlPath,
                    Path.Combine(_appRoot, "util", "libras_gloss.py"),
                    Path.Combine(_appRoot, "vlibras_adaptor.py"),
                    Path.Combine(_appRoot, "INSTALAR_E_USAR_WINDOWS.bat")
                };
                cmbFiles.Items.AddRange(labels);

                TextBox codeBox = new TextBox();
                codeBox.Multiline = true;
                codeBox.ReadOnly = true;
                codeBox.ScrollBars = ScrollBars.Both;
                codeBox.WordWrap = false;
                codeBox.Dock = DockStyle.Fill;
                codeBox.BackColor = Color.FromArgb(13, 19, 33);
                codeBox.ForeColor = Color.FromArgb(226, 232, 240);
                codeBox.Font = new Font("Consolas", 9.5f);

                Button btnCopy = CreateStyledButton("📋 Copiar Código", 495, 8, 155, 31, AccentBlue, Color.FromArgb(8, 47, 73));
                btnCopy.Click += delegate
                {
                    if (!string.IsNullOrEmpty(codeBox.Text))
                    {
                        Clipboard.SetText(codeBox.Text);
                        MessageBox.Show(dlg, "Código copiado para a área de transferência!", "Copiado", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                };

                Button btnOpenSrc = CreateStyledButton("📂 Abrir Pasta do Código", 660, 8, 195, 31, InputDark, TextPrimary);
                btnOpenSrc.Click += delegate
                {
                    Process.Start("explorer.exe", "\"" + _appRoot + "\"");
                };

                cmbFiles.SelectedIndexChanged += delegate
                {
                    int idx = cmbFiles.SelectedIndex;
                    if (idx <= 0)
                    {
                        codeBox.Text = BuildCodePreviewSummary();
                    }
                    else if (idx < relPaths.Length && File.Exists(relPaths[idx]))
                    {
                        codeBox.Text = File.ReadAllText(relPaths[idx], Encoding.UTF8).Replace("\r\n", "\n").Replace("\n", "\r\n");
                    }
                    else
                    {
                        codeBox.Text = "// Arquivo não encontrado em: " + relPaths[idx];
                    }
                    codeBox.SelectionStart = 0;
                    codeBox.ScrollToCaret();
                };

                topBar.Controls.AddRange(new Control[] { cmbFiles, btnCopy, btnOpenSrc });
                dlg.Controls.Add(codeBox);
                dlg.Controls.Add(topBar);

                cmbFiles.SelectedIndex = 0;
                dlg.ShowDialog(this);
            }
        }

        private void TranscodeWebmToMp4(string webmPath, string mp4Path, int fps)
        {
            string args = string.Format(CultureInfo.InvariantCulture,
                "-y -i \"{0}\" -vf \"fps={1},scale=trunc(iw/2)*2:trunc(ih/2)*2\" -c:v libx264 -preset veryfast -crf 23 -pix_fmt yuv420p -an -movflags +faststart -loglevel error \"{2}\"",
                webmPath, fps, mp4Path);
            RunFfmpeg(args);
        }

        private void MergePipFfmpeg(string sourceVid, string janelaVid, string srtPath, string outMp4, string pos, double scale, bool chroma)
        {
            string xy = "W-w-20:H-h-20";
            if (pos == "bottom-left") xy = "20:H-h-20";
            else if (pos == "top-right") xy = "W-w-20:20";
            else if (pos == "top-left") xy = "20:20";

            string scalePart = string.Format(CultureInfo.InvariantCulture, "[1:v][0:v]scale2ref=w=-2:h=ih*{0:0.00}[pip_s][base]", scale);
            string filter = chroma
                ? string.Format("{0};[pip_s]colorkey=0x00B140:0.26:0.10[pip_fg];[base][pip_fg]overlay={1}:eof_action=pass:shortest=0[vout]", scalePart, xy)
                : string.Format("{0};[base][pip_s]overlay={1}:eof_action=pass:shortest=0[vout]", scalePart, xy);

            bool hasSrt = !string.IsNullOrEmpty(srtPath) && File.Exists(srtPath);
            string srtInput = hasSrt ? string.Format(" -i \"{0}\"", srtPath) : "";
            string srtMap = hasSrt ? " -map 2:0 -c:s mov_text -metadata:s:s:0 language=por" : "";

            string args = string.Format(CultureInfo.InvariantCulture,
                "-y -i \"{0}\" -i \"{1}\"{2} -filter_complex \"{3}\" -map \"[vout]\" -map 0:a?{4} -c:v libx264 -preset veryfast -crf 23 -pix_fmt yuv420p -c:a copy -movflags +faststart -loglevel error \"{5}\"",
                sourceVid, janelaVid, srtInput, filter, srtMap, outMp4);
            RunFfmpeg(args);
        }

        private void RenderFastAssWindowMp4(IList<SubtitleCueItem> cues, string outMp4, double duration, string bgMode, int fps)
        {
            string bgHex = bgMode == "chroma" ? "0x00B140" : (bgMode == "light" ? "0xF8FAFC" : "0x101827");
            string glossCol = bgMode == "light" ? "&H009A3412" : "&H0066E0FF";
            string ptCol = bgMode == "light" ? "&H000F172A" : "&H00FFFFFF";
            string boxCol = bgMode == "light" ? "&H40CBD5E1" : "&H80000000";

            string tempAss = Path.Combine(Path.GetTempPath(), "lancap_fast_" + Guid.NewGuid().ToString("N") + ".ass");
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[Script Info]");
            sb.AppendLine("ScriptType: v4.00+");
            sb.AppendLine("PlayResX: 480");
            sb.AppendLine("PlayResY: 540");
            sb.AppendLine("WrapStyle: 0");
            sb.AppendLine();
            sb.AppendLine("[V4+ Styles]");
            sb.AppendLine("Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding");
            sb.AppendLine(string.Format("Style: Header,Arial,19,&H00FCE7A5,&H000000FF,&H00000000,{0},1,0,0,0,100,100,1,0,3,2,0,8,16,16,18,1", boxCol));
            sb.AppendLine(string.Format("Style: Gloss,Arial,29,{0},&H000000FF,&H00000000,{1},1,0,0,0,100,100,0.5,0,1,3,1,5,24,24,40,1", glossCol, boxCol));
            sb.AppendLine(string.Format("Style: PtSub,Arial,20,{0},&H000000FF,&H00000000,{1},0,0,0,0,100,100,0,0,3,2,0,2,18,18,22,1", ptCol, boxCol));
            sb.AppendLine();
            sb.AppendLine("[Events]");
            sb.AppendLine("Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text");
            sb.AppendLine(string.Format("Dialogue: 0,0:00:00.00,{0},Header,,0,0,0,,JANELA DE LIBRAS (GLOSA)", FormatAssTime(duration)));

            for (int i = 0; i < cues.Count; i++)
            {
                SubtitleCueItem c = cues[i];
                string st = FormatAssTime(c.StartSec);
                string en = FormatAssTime(c.EndSec);
                string g = EscapeAss(string.IsNullOrWhiteSpace(c.Gloss) ? c.Text.ToUpperInvariant() : c.Gloss);
                string p = EscapeAss(c.Text);
                sb.AppendLine(string.Format("Dialogue: 1,{0},{1},Gloss,,0,0,0,,{2}", st, en, g));
                sb.AppendLine(string.Format("Dialogue: 1,{0},{1},PtSub,,0,0,0,,{2}", st, en, p));
            }

            File.WriteAllText(tempAss, sb.ToString(), new UTF8Encoding(true));
            try
            {
                string escAss = tempAss.Replace('\\', '/').Replace(":", "\\:");
                string args = string.Format(CultureInfo.InvariantCulture,
                    "-y -f lavfi -i \"color=c={0}:s=480x540:d={1:0.000}:r={2}\" -vf \"ass='{3}'\" -c:v libx264 -preset ultrafast -crf 24 -pix_fmt yuv420p -movflags +faststart -loglevel error \"{4}\"",
                    bgHex, duration, fps, escAss, outMp4);
                RunFfmpeg(args);
            }
            finally
            {
                if (File.Exists(tempAss)) File.Delete(tempAss);
            }
        }

        private static string FormatAssTime(double sec)
        {
            if (sec < 0) sec = 0;
            long csTotal = (long)Math.Round(sec * 100.0);
            long h = csTotal / 360000L;
            long rem = csTotal % 360000L;
            long m = rem / 6000L;
            rem = rem % 6000L;
            long s = rem / 100L;
            long cs = rem % 100L;
            return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}.{3:00}", h, m, s, cs);
        }

        private static string EscapeAss(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("{", "\\{").Replace("}", "\\}").Replace("\r\n", "\\N").Replace("\n", "\\N");
        }

        private void WriteVlcBatHelper(string outDir, string janelaFile, string srtFile, string origVideoPath)
        {
            string mainTarget = !string.IsNullOrEmpty(origVideoPath) ? origVideoPath : "%~dp0SEU_VIDEO.mp4";
            string bat = "@echo off\r\n" +
                "set VLC_EXE=\"C:\\Program Files\\VideoLAN\\VLC\\vlc.exe\"\r\n" +
                "if not exist %VLC_EXE% set VLC_EXE=\"C:\\Program Files (x86)\\VideoLAN\\VLC\\vlc.exe\"\r\n" +
                "if not exist %VLC_EXE% set VLC_EXE=vlc\r\n" +
                string.Format("%VLC_EXE% \"{0}\" --input-slave=\"%~dp0{1}\" --sub-file=\"%~dp0{2}\"\r\n", mainTarget, janelaFile, srtFile);
            File.WriteAllText(Path.Combine(outDir, "abrir_sincronizado_no_vlc.bat"), bat, Encoding.Default);
        }

        private void OpenOutputInExplorer()
        {
            if (!string.IsNullOrEmpty(_lastGeneratedMainOutput) && File.Exists(_lastGeneratedMainOutput))
            {
                Process.Start("explorer.exe", "/select,\"" + _lastGeneratedMainOutput + "\"");
            }
            else if (Directory.Exists(_txtOutputDir.Text))
            {
                Process.Start("explorer.exe", "\"" + _txtOutputDir.Text + "\"");
            }
        }

        private void PlayInVlc()
        {
            string vlcExe = @"C:\Program Files\VideoLAN\VLC\vlc.exe";
            if (!File.Exists(vlcExe)) vlcExe = @"C:\Program Files (x86)\VideoLAN\VLC\vlc.exe";
            if (!File.Exists(vlcExe)) vlcExe = "vlc";

            try
            {
                if (!string.IsNullOrEmpty(_lastGeneratedMainOutput) && File.Exists(_lastGeneratedMainOutput))
                {
                    // Se o usuário tinha vídeo mas desmarcou o merge, sincroniza os dois vídeos via --input-slave!
                    if (!_pendingMergeVideo && !string.IsNullOrEmpty(_currentVideoPath) && File.Exists(_currentVideoPath))
                    {
                        string args = string.Format("\"{0}\" --input-slave=\"{1}\" --sub-file=\"{2}\"",
                            _currentVideoPath, _lastGeneratedJanelaMp4, _lastGeneratedSrt);
                        Process.Start(vlcExe, args);
                    }
                    else
                    {
                        Process.Start(vlcExe, "\"" + _lastGeneratedMainOutput + "\"");
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não foi possível abrir o VLC: " + ex.Message, "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ================= CACHE DE BUNDLES 3D VLIBRAS & SERVIDOR HTTP EMBUTIDO =================

        private string GetBundleCacheFile(string signName)
        {
            StringBuilder safe = new StringBuilder();
            for (int i = 0; i < signName.Length; i++)
            {
                char ch = signName[i];
                if (ch < 128 && (char.IsLetterOrDigit(ch) || ch == '_' || ch == '-')) safe.Append(ch);
                else safe.Append('_');
            }
            byte[] hash;
            using (SHA1 sha = SHA1.Create())
            {
                hash = sha.ComputeHash(Encoding.UTF8.GetBytes(signName));
            }
            StringBuilder hex = new StringBuilder(10);
            for (int i = 0; i < 5; i++) hex.Append(hash[i].ToString("x2"));
            return Path.Combine(_bundlesDir, safe.ToString() + "__" + hex.ToString() + ".unityfs");
        }

        private byte[] FetchOrCacheBundle(string rawSign)
        {
            string sign = Uri.UnescapeDataString(rawSign ?? "").Trim();
            if (sign.Length == 0) return null;

            // Caso o usuário tenha digitado a glosa sem acento (ex: MUSICA -> MÚSICA), resolve a chave oficial
            string canonical = _glossEngine != null ? _glossEngine.ResolveSign(sign) : null;
            if (canonical != null) sign = canonical;

            string cacheFile = GetBundleCacheFile(sign);
            if (File.Exists(cacheFile))
            {
                byte[] disk = File.ReadAllBytes(cacheFile);
                if (disk.Length > 64 && disk[0] == (byte)'U' && disk[1] == (byte)'n')
                    return disk;
            }

            string enc = Uri.EscapeDataString(sign);
            string[] urls = new string[]
            {
                "https://dicionario2.vlibras.gov.br/static/BUNDLES/2018.3.1/WEBGL/BR/" + enc,
                "https://dicionario2.vlibras.gov.br/2018.3.1/WEBGL/" + enc
            };
            for (int i = 0; i < urls.Length; i++)
            {
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(urls[i]);
                    req.Timeout = 8000;
                    req.ReadWriteTimeout = 8000;
                    req.UserAgent = "VLibras_Adaptor/2.1";
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream st = resp.GetResponseStream())
                    using (MemoryStream ms = new MemoryStream())
                    {
                        byte[] buf = new byte[16384];
                        int r;
                        while ((r = st.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, r);
                        byte[] data = ms.ToArray();
                        if (data.Length > 64 && data[0] == (byte)'U' && data[1] == (byte)'n')
                        {
                            try { File.WriteAllBytes(cacheFile, data); } catch { }
                            return data;
                        }
                    }
                }
                catch { }
            }
            return null;
        }

        private void PrefetchBundles(IList<SubtitleCueItem> cues)
        {
            HashSet<string> unique = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < cues.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(cues[i].Gloss))
                {
                    cues[i].Gloss = _glossEngine.Translate(cues[i].Text);
                }
                string[] parts = (cues[i].Gloss ?? "").Split(' ');
                for (int p = 0; p < parts.Length; p++)
                {
                    string tok = parts[p].Trim();
                    if (tok.Length > 0) unique.Add(tok);
                }
            }
            if (unique.Count == 0) return;

            List<string> list = new List<string>(unique);
            HashSet<string> verifiedOk = new HashSet<string>(StringComparer.Ordinal);
            int idx = 0;
            int workers = Math.Min(6, list.Count);
            ManualResetEvent doneEvt = new ManualResetEvent(false);
            int active = workers;

            for (int w = 0; w < workers; w++)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        while (true)
                        {
                            int myIdx = Interlocked.Increment(ref idx) - 1;
                            if (myIdx >= list.Count) break;
                            string s = list[myIdx];
                            if (FetchOrCacheBundle(s) != null)
                            {
                                lock (verifiedOk) verifiedOk.Add(s);
                            }
                        }
                    }
                    finally
                    {
                        if (Interlocked.Decrement(ref active) == 0)
                            doneEvt.Set();
                    }
                });
            }
            doneEvt.WaitOne(35000);

            // Auto-reparo anti-404: se algum sinal raro falhou no servidor, converte apenas ele em datilologia A-Z validada!
            for (int i = 0; i < cues.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(cues[i].Gloss)) continue;
                string[] parts = cues[i].Gloss.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                bool changed = false;
                List<string> repaired = new List<string>(parts.Length + 4);
                for (int p = 0; p < parts.Length; p++)
                {
                    string tok = parts[p];
                    if (verifiedOk.Contains(tok))
                    {
                        repaired.Add(tok);
                    }
                    else
                    {
                        changed = true;
                        string clean = LibrasGlossEngine.StripAccents(tok.ToUpperInvariant());
                        for (int c = 0; c < clean.Length; c++)
                        {
                            if (char.IsLetterOrDigit(clean[c]))
                            {
                                string chStr = clean[c].ToString();
                                FetchOrCacheBundle(chStr);
                                repaired.Add(chStr);
                            }
                        }
                    }
                }
                if (changed && repaired.Count > 0)
                {
                    cues[i].Gloss = string.Join(" ", repaired.ToArray());
                }
            }
        }

        private static string EscapeJson(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\') sb.Append("\\\\");
                else if (c == '"') sb.Append("\\\"");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 32) sb.AppendFormat("\\u{0:x4}", (int)c);
                else sb.Append(c);
            }
            return sb.ToString();
        }

        private static string BuildJobJson(IList<SubtitleCueItem> cues, double duration, string avatar, double speed, string bgMode, string captionMode, int fps, bool hasVideo)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{");
            sb.AppendFormat(CultureInfo.InvariantCulture, "\"autorun\":true,\"hasVideo\":{0},\"duration\":{1:0.000},\"avatar\":\"{2}\",\"speed\":{3:0.00},\"bgMode\":\"{4}\",\"captionMode\":\"{5}\",\"fps\":{6},\"cues\":[",
                hasVideo ? "true" : "false", duration, EscapeJson(avatar), speed, EscapeJson(bgMode), EscapeJson(captionMode), fps);

            for (int i = 0; i < cues.Count; i++)
            {
                if (i > 0) sb.Append(",");
                SubtitleCueItem c = cues[i];
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "{{\"index\":{0},\"start\":{1:0.000},\"end\":{2:0.000},\"text\":\"{3}\",\"gloss\":\"{4}\"}}",
                    c.Index, c.StartSec, c.EndSec, EscapeJson(c.Text), EscapeJson(c.Gloss));
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private void StartEmbeddedServer()
        {
            _server = new TcpListener(IPAddress.Loopback, 0);
            _server.Start();
            _serverPort = ((IPEndPoint)_server.LocalEndpoint).Port;

            Thread acceptThread = new Thread(delegate()
            {
                while (_runningServer)
                {
                    try
                    {
                        TcpClient client = _server.AcceptTcpClient();
                        ThreadPool.QueueUserWorkItem(HandleHttpClient, client);
                    }
                    catch
                    {
                        if (!_runningServer) break;
                    }
                }
            });
            acceptThread.IsBackground = true;
            acceptThread.Start();
        }

        private void HandleHttpClient(object stateObj)
        {
            TcpClient client = (TcpClient)stateObj;
            try
            {
                client.ReceiveTimeout = 60000;
                client.SendTimeout = 60000;
                using (NetworkStream ns = client.GetStream())
                {
                    // Lê cabeçalhos HTTP até \r\n\r\n
                    MemoryStream hdrBuf = new MemoryStream();
                    int matchState = 0;
                    while (true)
                    {
                        int b = ns.ReadByte();
                        if (b < 0) return;
                        hdrBuf.WriteByte((byte)b);
                        if ((matchState == 0 || matchState == 2) && b == '\r') matchState++;
                        else if ((matchState == 1 || matchState == 3) && b == '\n') matchState++;
                        else matchState = 0;
                        if (matchState == 4 || hdrBuf.Length > 32768) break;
                    }

                    string headerText = Encoding.UTF8.GetString(hdrBuf.ToArray());
                    string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length == 0) return;

                    string[] reqParts = lines[0].Split(' ');
                    if (reqParts.Length < 2) return;
                    string method = reqParts[0].ToUpperInvariant();
                    string rawUrl = reqParts[1];
                    string pathOnly = rawUrl;
                    string query = "";
                    int qIdx = rawUrl.IndexOf('?');
                    if (qIdx >= 0)
                    {
                        pathOnly = rawUrl.Substring(0, qIdx);
                        query = rawUrl.Substring(qIdx + 1);
                    }

                    long contentLen = 0;
                    for (int i = 1; i < lines.Length; i++)
                    {
                        if (lines[i].StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                        {
                            long.TryParse(lines[i].Substring(15).Trim(), out contentLen);
                        }
                    }

                    if (pathOnly == "/recorder" || pathOnly == "/")
                    {
                        byte[] html = File.Exists(_recorderHtmlPath)
                            ? File.ReadAllBytes(_recorderHtmlPath)
                            : Encoding.UTF8.GetBytes("<h1>studio_recorder.html ausente</h1>");
                        WriteHttpResponse(ns, "200 OK", "text/html; charset=utf-8", html);
                        return;
                    }

                    if (pathOnly == "/api/current-job")
                    {
                        WriteHttpResponse(ns, "200 OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(_activeJobJson));
                        return;
                    }

                    if (pathOnly == "/api/progress" && method == "POST")
                    {
                        int pct = 30;
                        if (query.StartsWith("pct=")) int.TryParse(query.Substring(4), out pct);
                        int mapped = Math.Min(84, 25 + (pct * 60 / 100));
                        SetBusyState(true, string.Format("Gravando Avatar 3D VLibras ({0}%)...", pct), mapped);
                        WriteHttpResponse(ns, "200 OK", "application/json", Encoding.UTF8.GetBytes("{\"ok\":true}"));
                        return;
                    }

                    if (pathOnly == "/api/cancel" && method == "POST")
                    {
                        SetBusyState(false, "Gravação 3D cancelada pelo usuário.", 0);
                        WriteHttpResponse(ns, "200 OK", "application/json", Encoding.UTF8.GetBytes("{\"ok\":true}"));
                        return;
                    }

                    if (pathOnly == "/api/upload-webm" && method == "POST")
                    {
                        string tempWebm = Path.Combine(_pendingOutputFolder, "_temp_capture.webm");
                        using (FileStream fs = new FileStream(tempWebm, FileMode.Create, FileAccess.Write))
                        {
                            byte[] chunk = new byte[65536];
                            long remaining = contentLen;
                            while (remaining > 0)
                            {
                                int toRead = (int)Math.Min(chunk.Length, remaining);
                                int got = ns.Read(chunk, 0, toRead);
                                if (got <= 0) break;
                                fs.Write(chunk, 0, got);
                                remaining -= got;
                            }
                        }

                        SetBusyState(true, "Convertendo gravação 3D para MP4 (H.264 compatível com VLC)...", 86);
                        string suffix = _pendingBgMode == "chroma" ? "_janela_libras_chromakey.mp4" : "_janela_libras.mp4";
                        string janelaMp4 = Path.Combine(_pendingOutputFolder, _pendingBaseName + suffix);
                        TranscodeWebmToMp4(tempWebm, janelaMp4, _pendingFps);
                        try { if (File.Exists(tempWebm)) File.Delete(tempWebm); } catch { }

                        FinalizeAndMergeOutputs(janelaMp4);
                        WriteHttpResponse(ns, "200 OK", "application/json", Encoding.UTF8.GetBytes("{\"ok\":true}"));
                        return;
                    }

                    if (pathOnly.StartsWith("/api/bundles/", StringComparison.Ordinal))
                    {
                        string signPart = pathOnly.Substring("/api/bundles/".Length).Trim('/');
                        byte[] bundle = FetchOrCacheBundle(signPart);
                        if (bundle != null)
                        {
                            WriteHttpResponse(ns, "200 OK", "application/octet-stream", bundle);
                        }
                        else
                        {
                            WriteHttpResponse(ns, "404 Not Found", "text/plain", Encoding.UTF8.GetBytes("Not found"));
                        }
                        return;
                    }

                    if (pathOnly.StartsWith("/unity/", StringComparison.Ordinal))
                    {
                        string rel = pathOnly.Substring("/unity/".Length).Replace('/', Path.DirectorySeparatorChar);
                        string full = Path.GetFullPath(Path.Combine(_unityDir, rel));
                        if (full.StartsWith(Path.GetFullPath(_unityDir), StringComparison.OrdinalIgnoreCase) && File.Exists(full))
                        {
                            string mime = "application/octet-stream";
                            string ext = Path.GetExtension(full).ToLowerInvariant();
                            if (ext == ".html") mime = "text/html; charset=utf-8";
                            else if (ext == ".js") mime = "application/javascript; charset=utf-8";
                            else if (ext == ".json") mime = "application/json; charset=utf-8";
                            else if (ext == ".wasm") mime = "application/wasm";
                            WriteHttpResponse(ns, "200 OK", mime, File.ReadAllBytes(full));
                            return;
                        }
                    }

                    WriteHttpResponse(ns, "404 Not Found", "text/plain", Encoding.UTF8.GetBytes("Not Found"));
                }
            }
            catch { }
            finally
            {
                try { client.Close(); } catch { }
            }
        }

        private static void WriteHttpResponse(NetworkStream ns, string status, string contentType, byte[] body)
        {
            string hdr = string.Format(CultureInfo.InvariantCulture,
                "HTTP/1.1 {0}\r\nContent-Type: {1}\r\nContent-Length: {2}\r\nAccess-Control-Allow-Origin: *\r\nConnection: close\r\n\r\n",
                status, contentType, body.Length);
            byte[] hdrBytes = Encoding.ASCII.GetBytes(hdr);
            ns.Write(hdrBytes, 0, hdrBytes.Length);
            if (body.Length > 0)
                ns.Write(body, 0, body.Length);
            ns.Flush();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _runningServer = false;
            try { if (_server != null) _server.Stop(); } catch { }
            base.OnFormClosing(e);
        }

        public int RunHeadlessBatch(string srtPath, string videoPath, string outFolder)
        {
            Directory.CreateDirectory(outFolder);
            string content = SubtitleParser.ReadTextSmart(srtPath);
            List<SubtitleCueItem> cues = SubtitleParser.Parse(content, Path.GetExtension(srtPath), _glossEngine);
            if (cues.Count == 0) return 2;

            string baseName = !string.IsNullOrEmpty(videoPath) && File.Exists(videoPath)
                ? Path.GetFileNameWithoutExtension(videoPath)
                : Path.GetFileNameWithoutExtension(srtPath);

            string savedSrt = Path.Combine(outFolder, baseName + ".srt");
            string savedGloss = Path.Combine(outFolder, baseName + "_glosa_libras.srt");
            File.WriteAllText(savedSrt, SubtitleParser.WriteSrt(cues, false), new UTF8Encoding(false));
            File.WriteAllText(savedGloss, SubtitleParser.WriteSrt(cues, true), new UTF8Encoding(false));

            double vidDur = (!string.IsNullOrEmpty(videoPath) && File.Exists(videoPath)) ? ProbeDuration(videoPath) : 0.0;
            double maxEnd = 1.0;
            for (int i = 0; i < cues.Count; i++)
                if (cues[i].EndSec > maxEnd) maxEnd = cues[i].EndSec;
            double totalDur = Math.Max(vidDur, maxEnd + 0.4);

            PrefetchBundles(cues);

            string janelaMp4 = Path.Combine(outFolder, baseName + "_janela_libras.mp4");
            RenderFastAssWindowMp4(cues, janelaMp4, totalDur, "dark", 20);

            if (!string.IsNullOrEmpty(videoPath) && File.Exists(videoPath))
            {
                string mergedMp4 = Path.Combine(outFolder, baseName + "_com_janela_libras.mp4");
                MergePipFfmpeg(videoPath, janelaMp4, savedSrt, mergedMp4, "bottom-right", 0.34, false);
            }
            WriteVlcBatHelper(outFolder, Path.GetFileName(janelaMp4), Path.GetFileName(savedSrt), videoPath);
            _runningServer = false;
            try { if (_server != null) _server.Stop(); } catch { }
            return 0;
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            // Habilita TLS 1.2 no .NET Framework 4.8 para download de bundles HTTPS
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;

            if (args != null && args.Length >= 3 && args[0] == "--batch")
            {
                string srtArg = args[1];
                string vidArg = args.Length >= 4 ? args[2] : "";
                string outArg = args.Length >= 4 ? args[3] : args[2];
                MainForm headless = new MainForm();
                return headless.RunHeadlessBatch(srtArg, vidArg, outArg);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            MainForm form = new MainForm();
            if (args != null && args.Length > 0 && File.Exists(args[0]))
            {
                string ext = Path.GetExtension(args[0]).ToLowerInvariant();
                if (ext == ".srt" || ext == ".vtt" || ext == ".ass" || ext == ".txt")
                    form.LoadSubtitleFile(args[0]);
                else
                    form.SetVideoFile(args[0]);
            }
            Application.Run(form);
            return 0;
        }
    }
}
