# -*- coding: utf-8 -*-
"""
Compilador Híbrido Ultraleve PT-BR -> Glosa Libras (VLibras 22.498 Sinais).
Aprimorado para cobertura completa de diálogos curtos, imperativos/subjuntivos,
ênclises pronominais (-se, -lo, -la), diminutivos (-inho) e audiodescrições/SDH ([música], (risos)).
"""

from __future__ import annotations

import re
import time
import unicodedata
from pathlib import Path
from typing import Dict, List, Optional, Set, Tuple

import requests

BASE_DIR = Path(__file__).resolve().parent.parent
SIGNS_FILE = BASE_DIR / "local_cache" / "vlibras_signs.txt"

_TOKEN_RE = re.compile(r"[A-Za-zÀ-ÖØ-öø-ÿ0-9]+(?:-[A-Za-zÀ-ÖØ-öø-ÿ0-9]+)*")

# Apenas artigos, preposições puras, conjunção "E" e clíticos reflexivos vazios.
# Verbos de sentido (FOI, ESTÁ, ERA) e pronomes oblíquos (ME, TE, NOS) NÃO são apagados cegamente!
_STOPWORDS_LIBRAS: Set[str] = {
    "O", "A", "OS", "AS", "UM", "UMA", "UNS", "UMAS",
    "DE", "DO", "DA", "DOS", "DAS", "DUM", "DUMA",
    "EM", "NO", "NA", "NUM", "NUMA",
    "AO", "AOS", "À", "ÀS", "PELO", "PELA", "PELOS", "PELAS",
    "E", "QUE", "SE", "LHE", "LHES",
    # Cópulas puras no presente apenas quando há outras palavras de conteúdo na frase
    "É", "SÃO", "SOU", "SOMOS", "ESTÁ", "ESTÃO", "ESTOU", "ESTAMOS",
}

# Substituições de expressões multi-palavra de diálogo e audiodescrição ANTES da tokenização
_PHRASE_REWRITES: Tuple[Tuple[re.Pattern[str], str], ...] = (
    (re.compile(r"\bo\s+que\s+foi\b", re.IGNORECASE), "O_QUE ACONTECER"),
    (re.compile(r"\bao\s+fundo\b", re.IGNORECASE), "ATRÁS"),
    (re.compile(r"\bno\s+fundo\b", re.IGNORECASE), "ATRÁS"),
    (re.compile(r"\ba\s+gente\b", re.IGNORECASE), "NÓS"),
    (re.compile(r"\bsei\s+l[aá]\b", re.IGNORECASE), "NÃO SABER"),
    (re.compile(r"\bcom\s+certeza\b", re.IGNORECASE), "CERTEZA"),
    (re.compile(r"\bde\s+repente\b", re.IGNORECASE), "RÁPIDO SURPRESA"),
    (re.compile(r"\bem\s+sil[êe]ncio\b", re.IGNORECASE), "SILÊNCIO"),
    (re.compile(r"\bvoz\s+baixa\b", re.IGNORECASE), "VOZ BAIXO"),
)

# Clíticos enclíticos ligados por hífen (ex: aproxima-se, olha-o, fazê-lo, vê-la, dá-lhe)
_ENCLITIC_PRONOUNS: Set[str] = {
    "SE", "ME", "TE", "NOS", "VOS", "LHE", "LHES",
    "O", "A", "OS", "AS", "LO", "LA", "LOS", "LAS", "NO", "NA", "NAS",
}

_ENCLITIC_MEANING: Dict[str, str] = {
    "ME": "EU",
    "TE": "VOCÊ",
    "NOS": "NÓS",
    "LHE": "ELE",
    "LHES": "ELES",
}

# Mapeamento semântico de irregulares, subjuntivos/imperativos e vocabulário de audiodescrição (SDH)
_IRREGULAR_MAP: Dict[str, str] = {
    # Abreviações e pronomes
    "VC": "VOCÊ", "VCS": "VOCÊ", "VOCES": "VOCÊ", "VOCÊS": "VOCÊ",
    "TB": "TAMBÉM", "TBM": "TAMBÉM", "PQ": "PORQUE", "QDO": "QUANDO",
    "PFV": "POR_FAVOR", "BLZ": "TUDO_BEM", "OBG": "OBRIGADO", "OBRIGADA": "OBRIGADO",
    "BEM-VINDA": "BEM_VINDO", "BEM-VINDO": "BEM_VINDO", "BEMVINDO": "BEM_VINDO", "BEMVINDA": "BEM_VINDO",
    "ME": "EU", "MIM": "EU", "COMIGO": "EU",
    "TE": "VOCÊ", "TI": "VOCÊ", "CONTIGO": "VOCÊ",
    "NOS": "NÓS", "CONOSCO": "NÓS",
    "MINHA": "MEU", "MEUS": "MEU", "MINHAS": "MEU",
    "SUA": "SEU", "SEUS": "SEU", "SUAS": "SEU",
    "TUA": "TEU", "TEUS": "TEU", "TUAS": "TEU",
    "NOSSA": "NOSSO", "NOSSOS": "NOSSO", "NOSSAS": "NOSSO",
    "ESTA": "ESSE", "ESTE": "ESSE", "ISTO": "ISSO", "ESSA": "ESSE", "ESSES": "ESSE", "ESSAS": "ESSE",
    "AQUELA": "AQUELE", "AQUELES": "AQUELE", "AQUELAS": "AQUELE", "AQUILO": "AQUELE",
    # Ser / Estar / Ter / Haver (quando carregam sentido ou passado)
    "FOI": "IR", "FORAM": "IR", "FUI": "IR", "FOMOS": "IR",
    "ERA": "PASSADO", "ERAM": "PASSADO", "ESTAVA": "ESTAR", "ESTAVAM": "ESTAR", "ESTEVE": "ESTAR",
    "SEJA": "SER", "SEJAM": "SER", "ESTEJA": "ESTAR", "ESTEJAM": "ESTAR",
    "TEM": "TER", "TENHO": "TER", "TEMOS": "TER", "TÊM": "TER", "TINHA": "TER", "TINHAM": "TER",
    "TEVE": "TER", "TIVERAM": "TER", "TENHA": "TER", "TENHAM": "TER",
    "HÁ": "TER", "HAVIA": "TER", "HOUVE": "TER",
    # Ir / Vir
    "VOU": "IR", "VAI": "IR", "VAMOS": "IR", "VÃO": "IR", "VÁ": "IR", "VÃO": "IR", "IA": "IR", "IAM": "IR",
    "VENHO": "VIR", "VEM": "VIR", "VÊM": "VIR", "VEIO": "VIR", "VIERAM": "VIR", "VENHA": "VIR", "VENHAM": "VIR",
    # Fazer / Dizer / Trazer
    "FAÇO": "FAZER", "FAZ": "FAZER", "FAZEM": "FAZER", "FEZ": "FAZER", "FIZ": "FAZER",
    "FIZERAM": "FAZER", "FAZENDO": "FAZER", "FEITO": "FAZER", "FAÇA": "FAZER", "FAÇAM": "FAZER",
    "DIGO": "DIZER", "DIZ": "DIZER", "DIZEM": "DIZER", "DISSE": "DIZER", "DISSERAM": "DIZER",
    "DITO": "DIZER", "DIGA": "DIZER", "DIGAM": "DIZER",
    "TRAGO": "TRAZER", "TRAZ": "TRAZER", "TROUXE": "TRAZER", "TROUXERAM": "TRAZER", "TRAGA": "TRAZER",
    # Poder / Querer / Saber / Dever
    "POSSO": "PODER", "PODE": "PODER", "PODEM": "PODER", "PODIA": "PODER", "PÔDE": "PODER",
    "PUDERAM": "PODER", "POSSA": "PODER",
    "QUERO": "QUERER", "QUER": "QUERER", "QUEREM": "QUERER", "QUIS": "QUERER", "QUERIA": "QUERER", "QUEIRA": "QUERER",
    "SEI": "SABER", "SABE": "SABER", "SABEM": "SABER", "SABIA": "SABER", "SOUBE": "SABER", "SAIBA": "SABER",
    # Ver / Ouvir / Dar / Pôr / Sair / Cair
    "VEJO": "VER", "VÊ": "VER", "VEEM": "VER", "VI": "VER", "VIU": "VER", "VIRAM": "VER",
    "VISTO": "VER", "VENDO": "VER", "VEJA": "VER", "VEJAM": "VER",
    "OUÇO": "OUVIR", "OUVE": "OUVIR", "OUVEM": "OUVIR", "OUVI": "OUVIR", "OUVIU": "OUVIR",
    "OUVIRAM": "OUVIR", "OUÇA": "OUVIR", "OUÇAM": "OUVIR",
    "PEÇO": "PEDIR", "PEDE": "PEDIR", "PEDIU": "PEDIR", "PEDIRAM": "PEDIR", "PEÇA": "PEDIR",
    "SINTO": "SENTIR", "SENTE": "SENTIR", "SENTIU": "SENTIR", "SINTA": "SENTIR",
    "DOU": "DAR", "DÁ": "DAR", "DÃO": "DAR", "DEI": "DAR", "DEU": "DAR", "DERAM": "DAR", "DÊ": "DAR",
    "PONHO": "COLOCAR", "PÕE": "COLOCAR", "PÔS": "COLOCAR", "PUSERAM": "COLOCAR", "PONHA": "COLOCAR",
    "SAIO": "SAIR", "SAI": "SAIR", "SAIU": "SAIR", "SAÍRAM": "SAIR", "SAIA": "SAIR",
    "CAIO": "CAIR", "CAI": "CAIR", "CAIU": "CAIR", "CAÍRAM": "CAIR", "CAIA": "CAIR",
    # Outros verbos frequentes
    "PRECISO": "PRECISAR", "PRECISA": "PRECISAR", "PRECISAM": "PRECISAR",
    "CONSIGO": "CONSEGUIR", "CONSEGUE": "CONSEGUIR", "CONSEGUEM": "CONSEGUIR", "CONSEGUIU": "CONSEGUIR",
    "SIGO": "SEGUIR", "SEGUE": "SEGUIR", "SEGUIU": "SEGUIR", "SIGA": "SEGUIR",
    "DURMO": "DORMIR", "DORME": "DORMIR", "DORMIU": "DORMIR",
    "FICO": "FICAR", "FICA": "FICAR", "FICOU": "FICAR", "FICARAM": "FICAR", "FIQUE": "FICAR",
    "FALO": "FALAR", "FALA": "FALAR", "FALOU": "FALAR", "FALANDO": "FALAR", "FALE": "FALAR",
    # Audiodescrição / Legendas Descritivas (SDH / Closed Captions)
    "TENSO": "TENSÃO", "TENSA": "TENSÃO", "TENSOS": "TENSÃO", "TENSAS": "TENSÃO",
    "FUNDO": "ATRÁS",
    "LEVE": "SUAVE", "LEVEMENTE": "SUAVE", "SUAVEMENTE": "SUAVE",
    "DEVAGARINHO": "DEVAGAR", "RAPIDINHO": "RÁPIDO", "POUQUINHO": "POUCO", "PERTINHO": "PERTO",
    "SOZINHA": "SOZINHO", "CRIANCINHA": "CRIANÇA", "CRIANÇAS": "CRIANÇA",
    "RISOS": "RIR", "RISADA": "RIR", "RISADAS": "RIR", "RINDO": "RIR", "GARGALHADA": "RIR", "GARGALHADAS": "RIR",
    "APLAUSOS": "APLAUSO", "APLAUDINDO": "APLAUDIR",
    "CHORANDO": "CHORAR", "CHORO": "CHORAR", "SOLUÇOS": "CHORAR",
    "GRITANDO": "GRITAR", "GRITO": "GRITAR", "GRITOS": "GRITAR", "BERRO": "GRITAR",
    "SUSPIRO": "SUSPIRAR", "SUSPIROS": "SUSPIRAR", "SUSPIRANDO": "SUSPIRAR",
    "SUSSURRO": "VOZ", "SUSSURROS": "VOZ", "SUSSURRANDO": "VOZ", "MURMÚRIO": "VOZ",
    "PASSOS": "PASSO", "BATIDA": "BATER", "BATIDAS": "BATER", "BATENDO": "BATER",
    "ABRINDO": "ABRIR", "FECHANDO": "FECHAR", "TOCANDO": "TOCAR",
    "BARULHOS": "BARULHO", "RUÍDO": "BARULHO", "RUÍDOS": "BARULHO",
    "EXPLOSÕES": "EXPLOSÃO", "TIROS": "TIRO", "TROVÕES": "TROVÃO",
    "PLATÉIA": "PÚBLICO", "PLATEIA": "PÚBLICO",
}

# Sufixos verbais regulares (incluindo subjuntivo -EM/-EMOS -> AR e -AM/-AMOS -> ER/IR)
_VERB_SUFFIXES: Tuple[Tuple[str, Tuple[str, ...]], ...] = (
    ("ÁVAMOS", ("AR",)),
    ("ARÍAMOS", ("AR",)),
    ("ERÍAMOS", ("ER",)),
    ("IRÍAMOS", ("IR",)),
    ("ÁSSEMOS", ("AR",)),
    ("ÊSSEMOS", ("ER",)),
    ("ÍSSEMOS", ("IR",)),
    ("ANDO", ("AR",)),
    ("ENDO", ("ER",)),
    ("INDO", ("IR",)),
    ("ARAM", ("AR",)),
    ("ERAM", ("ER",)),
    ("IRAM", ("IR",)),
    ("ARÃO", ("AR",)),
    ("ERÃO", ("ER",)),
    ("IRÃO", ("IR",)),
    ("ARIA", ("AR",)),
    ("ERIA", ("ER",)),
    ("IRIA", ("IR",)),
    ("AVAM", ("AR",)),
    ("ASSE", ("AR",)),
    ("ESSE", ("ER",)),
    ("ISSE", ("IR",)),
    ("AMOS", ("AR", "ER", "IR")),
    ("EMOS", ("ER", "AR")),
    ("IMOS", ("IR",)),
    ("ASTE", ("AR",)),
    ("ESTE", ("ER",)),
    ("ISTE", ("IR",)),
    ("AVA", ("AR",)),
    ("IAM", ("ER", "IR")),
    ("ARÁ", ("AR",)),
    ("ERÁ", ("ER",)),
    ("IRÁ", ("IR",)),
    ("ADO", ("AR",)),
    ("ADA", ("AR",)),
    ("IDO", ("ER", "IR")),
    ("IDA", ("ER", "IR")),
    ("OU", ("AR",)),
    ("EI", ("AR",)),
    ("EU", ("ER",)),
    ("IU", ("IR",)),
    ("IA", ("ER", "IR")),
    ("AM", ("AR", "ER", "IR")),
    ("EM", ("ER", "IR", "AR")),
)

# Fallback para enunciados curtíssimos compostos apenas por cópula (ex: "É!", "É?", "Está!")
_SHORT_UTTERANCE_FALLBACK: Dict[str, str] = {
    "É": "SIM",
    "E": "SIM",
    "SOU": "EU",
    "SOMOS": "NÓS",
    "SÃO": "SIM",
    "ESTÁ": "ESTAR",
    "ESTOU": "ESTAR",
    "ESTAMOS": "ESTAR",
    "ESTÃO": "ESTAR",
    "QUE": "O_QUE",
}


def strip_accents(text: str) -> str:
    nfkd = unicodedata.normalize("NFKD", text)
    return "".join(ch for ch in nfkd if not unicodedata.combining(ch))


class LibrasGlossCompiler:
    """Traduz sentenças e descrições PT-BR em Glosa Libras validada contra os 22.498 sinais do VLibras."""

    def __init__(self, signs_path: Optional[Path] = None, allow_online_api: bool = False):
        self.signs_path = Path(signs_path or SIGNS_FILE)
        self.allow_online_api = allow_online_api
        self._online_circuit_open_until: float = 0.0

        self.exact_signs: Set[str] = set()
        self.ascii_signs: Dict[str, str] = {}
        self._load_dictionary()

    def _load_dictionary(self) -> None:
        if not self.signs_path.is_file():
            for ch in "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789":
                self.exact_signs.add(ch)
                self.ascii_signs[ch] = ch
            return

        with open(self.signs_path, "r", encoding="utf-8") as f:
            for line in f:
                sign = line.strip()
                if not sign:
                    continue
                self.exact_signs.add(sign)
                key = strip_accents(sign)
                if key not in self.ascii_signs or sign == key:
                    self.ascii_signs[key] = sign

    def resolve_sign(self, candidate: str) -> Optional[str]:
        if not candidate:
            return None
        up = candidate.upper()
        if up in self.exact_signs:
            return up
        asc = strip_accents(up)
        return self.ascii_signs.get(asc)

    def _try_verb_stems(self, stem: str, endings: Tuple[str, ...]) -> Optional[str]:
        for end in endings:
            stems = [stem]
            if end == "AR":
                if stem.endswith("QU"):
                    stems.append(stem[:-2] + "C")
                elif stem.endswith("GU"):
                    stems.append(stem[:-2] + "G")
                elif stem.endswith("Ç"):
                    stems.append(stem[:-1] + "C")
                elif stem.endswith("C"):
                    stems.append(stem[:-1] + "Ç")
            elif end in ("ER", "IR"):
                if stem.endswith("C"):
                    stems.append(stem[:-1] + "Ç")
                elif stem.endswith("J"):
                    stems.append(stem[:-1] + "G")
                elif stem.endswith("G"):
                    stems.append(stem + "U")
                elif stem.endswith("GU"):
                    stems.append(stem[:-1])
            for st in stems:
                if len(st) >= 2:
                    hit = self.resolve_sign(st + end)
                    if hit:
                        return hit
        return None

    def _try_diminutive_or_superlative(self, up: str) -> Optional[str]:
        # Superlativos: -ÍSSIMO / -ÍSSIMA / -ISSIMO / -ISSIMA
        asc = strip_accents(up)
        for sup in ("ISSIMO", "ISSIMA", "ISSIMOS", "ISSIMAS"):
            if asc.endswith(sup) and len(up) > len(sup) + 2:
                base = up[: -len(sup)]
                for cand in (base + "O", base + "A", base + "E", base):
                    hit = self.resolve_sign(cand)
                    if hit:
                        return hit

        # Diminutivos: -ZINHO / -ZINHA / -INHO / -INHA (com reparo qu->c/que, gu->g/gue)
        for dim in ("ZINHOS", "ZINHAS", "ZINHO", "ZINHA"):
            if up.endswith(dim) and len(up) > len(dim) + 2:
                base = up[: -len(dim)]
                hit = self.resolve_sign(base)
                if hit:
                    return hit

        for dim in ("INHOS", "INHAS", "INHO", "INHA"):
            if up.endswith(dim) and len(up) > len(dim) + 2:
                stem = up[: -len(dim)]
                cands = [stem + "O", stem + "A", stem + "E", stem]
                if stem.endswith("QU"):
                    cands.extend([stem[:-2] + "CO", stem[:-2] + "CA", stem + "E"])
                elif stem.endswith("GU"):
                    cands.extend([stem[:-2] + "GO", stem[:-2] + "GA", stem + "E"])
                elif stem.endswith("C"):
                    cands.append(stem[:-1] + "ÇO")
                    cands.append(stem[:-1] + "ÇA")
                for cand in cands:
                    hit = self.resolve_sign(cand)
                    if hit:
                        return hit
        return None

    def _stem_and_match(self, word: str) -> Optional[str]:
        up = word.upper()

        # 1. Lema irregular / sinônimo SDH prioritário (evita falsos positivos como FUNDO->FUNDAR)
        irr = _IRREGULAR_MAP.get(up) or _IRREGULAR_MAP.get(strip_accents(up))
        if irr:
            hit = self.resolve_sign(irr)
            if hit:
                return hit

        # 2. Match direto ou sem acento no léxico de 22.498 sinais
        direct = self.resolve_sign(up)
        if direct:
            return direct

        # 3. Hífen <-> Underscore (ex: BEM-VINDO -> BEM_VINDO)
        if "-" in up:
            hit = self.resolve_sign(up.replace("-", "_")) or self.resolve_sign(up.replace("-", ""))
            if hit:
                return hit

        # 4. Diminutivos e superlativos (-inho, -zinho, -íssimo)
        dim_hit = self._try_diminutive_or_superlative(up)
        if dim_hit:
            return dim_hit

        # 5. Advérbios em -MENTE -> adjetivo base
        if up.endswith("MENTE") and len(up) > 7:
            base = up[:-5]
            for cand in (base, base[:-1] + "O" if base.endswith("A") else base):
                hit = self.resolve_sign(cand)
                if hit:
                    return hit

        # 6. Plural -> Singular e Feminino -> Masculino nominal
        nominal_candidates: List[str] = []
        if up.endswith(("ÕES", "ÃES", "OES", "AES")) and len(up) > 4:
            nominal_candidates.append(up[:-3] + "ÃO")
        if up.endswith("AIS") and len(up) > 4:
            nominal_candidates.append(up[:-3] + "AL")
        if up.endswith(("ÉIS", "EIS")) and len(up) > 4:
            nominal_candidates.append(up[:-3] + "EL")
        if up.endswith(("ÓIS", "OIS")) and len(up) > 4:
            nominal_candidates.append(up[:-3] + "OL")
        if up.endswith("IS") and len(up) > 4:
            nominal_candidates.append(up[:-2] + "IL")
        if up.endswith("NS") and len(up) > 3:
            nominal_candidates.append(up[:-2] + "M")
        if up.endswith(("RES", "ZES", "SES")) and len(up) > 4:
            nominal_candidates.append(up[:-2])
        if up.endswith("S") and len(up) > 2:
            sing = up[:-1]
            nominal_candidates.append(sing)
            if sing.endswith("A") and len(sing) > 2:
                nominal_candidates.append(sing[:-1] + "O")
        if up.endswith("A") and len(up) > 3:
            nominal_candidates.append(up[:-1] + "O")
        if up.endswith("ORA") and len(up) > 4:
            nominal_candidates.append(up[:-1])

        for cand in nominal_candidates:
            hit = self.resolve_sign(cand)
            if hit:
                return hit
            dim_cand = self._try_diminutive_or_superlative(cand)
            if dim_cand:
                return dim_cand

        # 7. Desinências verbais regulares -> Infinitivo (-AR / -ER / -IR)
        asc = strip_accents(up)
        for suffix, endings in _VERB_SUFFIXES:
            suffix_asc = strip_accents(suffix)
            if (up.endswith(suffix) or asc.endswith(suffix_asc)) and len(up) > len(suffix) + 1:
                stem = up[: -len(suffix)]
                hit = self._try_verb_stems(stem, endings)
                if hit:
                    return hit

        # 8. Presente do indicativo E imperativo/subjuntivo (-a/-e/-o -> testar AR, ER, IR com reparo ortográfico!)
        if len(up) >= 4 and up[-1] in ("A", "E", "O"):
            stem = up[:-1]
            endings = (
                ("AR", "ER", "IR")
                if up[-1] == "A"
                else ("ER", "IR", "AR")
                if up[-1] == "E"
                else ("AR", "ER", "IR")
            )
            hit = self._try_verb_stems(stem, endings)
            if hit:
                return hit

        return None

    def _split_enclitic(self, tok: str) -> Optional[List[str]]:
        """Trata verbos com ênclise pronominal (aproxima-se, fazê-lo, vê-la, olha-o, dá-lhe)."""
        if "-" not in tok:
            return None
        parts = tok.split("-")
        if len(parts) != 2:
            return None
        verb_part, clitic = parts[0], parts[1]
        clitic_asc = strip_accents(clitic)
        if clitic not in _ENCLITIC_PRONOUNS and clitic_asc not in _ENCLITIC_PRONOUNS:
            return None

        # Restaura infinitivo em formas como fazê-lo -> fazer, amá-la -> amar, vê-lo -> ver, pô-lo -> colocar
        verb_candidates = [verb_part]
        if clitic_asc in ("LO", "LA", "LOS", "LAS"):
            v_asc = strip_accents(verb_part)
            if v_asc.endswith("A"):
                verb_candidates.insert(0, verb_part[:-1] + "AR")
            elif v_asc.endswith("E"):
                verb_candidates.insert(0, verb_part[:-1] + "ER")
            elif v_asc.endswith("I"):
                verb_candidates.insert(0, verb_part[:-1] + "IR")
            elif v_asc.endswith("O"):
                verb_candidates.insert(0, "COLOCAR")

        resolved_verb: Optional[str] = None
        for vc in verb_candidates:
            resolved_verb = self._stem_and_match(vc)
            if resolved_verb:
                break

        if not resolved_verb:
            return None

        out = [resolved_verb]
        pron = _ENCLITIC_MEANING.get(clitic) or _ENCLITIC_MEANING.get(clitic_asc)
        if pron:
            p_sign = self.resolve_sign(pron)
            if p_sign:
                out.append(p_sign)
        return out

    def _fingerspell(self, word: str) -> List[str]:
        clean = strip_accents(word.upper())
        return [ch for ch in clean if ch.isalnum()]

    def _try_online_vlibras(self, text: str) -> Optional[str]:
        if not self.allow_online_api:
            return None
        now = time.monotonic()
        if now < self._online_circuit_open_until:
            return None
        try:
            resp = requests.post(
                "https://traducao2.vlibras.gov.br/translate",
                json={"text": text},
                timeout=1.5,
            )
            if resp.status_code == 200:
                body = resp.text.strip()
                if body.startswith("{"):
                    import json
                    parsed = json.loads(body)
                    if "error" in parsed:
                        self._online_circuit_open_until = now + 300.0
                        return None
                    body = parsed.get("traducao", "")
                if body:
                    return body.strip().upper()
            self._online_circuit_open_until = now + 300.0
        except Exception:
            self._online_circuit_open_until = now + 300.0
        return None

    def translate_to_gloss(self, text: str) -> str:
        if not text or not text.strip():
            return ""

        online = self._try_online_vlibras(text)
        if online:
            return online

        # Notas musicais ♪ / ♫ em legendas SDH viram sinal explícito MÚSICA
        pre = text
        has_music_symbol = ("♪" in pre) or ("♫" in pre)
        pre = pre.replace("♪", " ").replace("♫", " ")

        for pat, repl in _PHRASE_REWRITES:
            pre = pat.sub(repl, pre)

        # Permite underscores vindos de _PHRASE_REWRITES ou edições manuais
        raw_tokens = re.findall(r"[A-Za-zÀ-ÖØ-öø-ÿ0-9_]+(?:-[A-Za-zÀ-ÖØ-öø-ÿ0-9]+)*", pre)
        if not raw_tokens:
            if has_music_symbol:
                return self.resolve_sign("MÚSICA") or "MÚSICA"
            return ""

        upper_tokens = [t.upper() for t in raw_tokens]
        n = len(upper_tokens)
        gloss_tokens: List[str] = []

        if has_music_symbol and "MÚSICA" not in upper_tokens and "MUSICA" not in upper_tokens:
            m_hit = self.resolve_sign("MÚSICA")
            if m_hit:
                gloss_tokens.append(m_hit)

        i = 0
        while i < n:
            # 1. Token já pré-composto com '_' (ex: O_QUE, POR_FAVOR)
            if "_" in upper_tokens[i]:
                hit = self.resolve_sign(upper_tokens[i])
                if hit:
                    gloss_tokens.append(hit)
                    i += 1
                    continue

            # 2. Busca gulosa de expressões compostas de até 4 palavras (ex: BOM_DIA, LÍNGUA_DE_SINAIS)
            matched_compound: Optional[str] = None
            matched_span = 1
            max_w = min(4, n - i)
            for w in range(max_w, 1, -1):
                phrase = "_".join(upper_tokens[i : i + w])
                hit = self.resolve_sign(phrase)
                if hit:
                    matched_compound = hit
                    matched_span = w
                    break

            if matched_compound:
                gloss_tokens.append(matched_compound)
                i += matched_span
                continue

            tok = upper_tokens[i]
            i += 1

            # 3. Números
            if tok.isdigit():
                hit = self.resolve_sign(tok)
                if hit:
                    gloss_tokens.append(hit)
                else:
                    gloss_tokens.extend(list(tok))
                continue

            # 4. Ênclise verbal (ex: aproxima-se, fazê-lo, olha-o)
            enclitic_res = self._split_enclitic(tok)
            if enclitic_res:
                gloss_tokens.extend(enclitic_res)
                continue

            # 5. Omissão de artigos/preposições/conjunção "E"
            if tok in _STOPWORDS_LIBRAS or strip_accents(tok) in _STOPWORDS_LIBRAS:
                continue

            # 6. Resolução morfológica no léxico de 22.498 sinais
            sign = self._stem_and_match(tok)
            if sign:
                gloss_tokens.append(sign)
            else:
                # Se for palavra composta com hífen não-enclítica (ex: guarda-chuva / norte-americano), tenta partes separadas
                if "-" in tok:
                    sub_parts = [p for p in tok.split("-") if p]
                    sub_resolved = [self._stem_and_match(p) for p in sub_parts]
                    if all(sub_resolved):
                        gloss_tokens.extend([s for s in sub_resolved if s])
                        continue
                gloss_tokens.extend(self._fingerspell(tok))

        # 7. Garantia anti-vazio: se uma fala curta como "É!" ou "Está?" ficou vazia após stopwords,
        # preserva o sinal semântico correspondente (SIM / VERDADE / ESTAR) para o avatar NUNCA ficar imóvel!
        if not gloss_tokens and upper_tokens:
            is_question = "?" in text
            for ut in upper_tokens:
                fb = _SHORT_UTTERANCE_FALLBACK.get(ut) or _SHORT_UTTERANCE_FALLBACK.get(strip_accents(ut))
                if fb:
                    if is_question and fb == "SIM":
                        fb = "VERDADE"
                    hit = self.resolve_sign(fb) or self._stem_and_match(ut)
                    if hit:
                        gloss_tokens.append(hit)
                        break
            if not gloss_tokens:
                gloss_tokens.extend(self._fingerspell(upper_tokens[0]))

        return " ".join(gloss_tokens)


_DEFAULT_COMPILER: Optional[LibrasGlossCompiler] = None


def get_gloss_compiler(allow_online_api: bool = False) -> LibrasGlossCompiler:
    global _DEFAULT_COMPILER
    if _DEFAULT_COMPILER is None:
        _DEFAULT_COMPILER = LibrasGlossCompiler(allow_online_api=allow_online_api)
    return _DEFAULT_COMPILER
