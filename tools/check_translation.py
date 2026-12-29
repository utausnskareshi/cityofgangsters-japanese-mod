"""translation/ja*.txt を、インストール済みのゲームの英語と照らし合わせて検査する。

使い方: python tools/check_translation.py [--missing work/missing.tsv] [--notes] [--dir フォルダ]
  --missing  訳のない項目を誤りにせず、このファイルに書き出す (ゲームの英語原文が入るので、公開しないこと。work/ は Git の対象外)
  --notes    直さなくてもよい「注意」も表示する
  --dir      検査するフォルダ (既定は translation/)

訳を直したときや、ゲームが更新されたときに使う。「誤り」が1件でもあれば終了コードは 1。
ゲームの場所は自動で探す。見つからないときは、環境変数 COG_GAME_DIR にゲームのフォルダを設定する。
"""
from __future__ import annotations

import argparse
import collections
import os
import re
import sys
import unicodedata

import coglib

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MARK = "CityOfGangstersJP"  # 見出し行の3列目。日本語化ツールは、これで自分のファイルを見分ける (Payload.cs)
TOKEN = re.compile(r"\{[^{}]*\}")
TAG = re.compile(r"</?[A-Za-z#][^<>]*>")
JA = "\u3041-\u30ff\u4e00-\u9fff"
# 訳文に英字のまま出てきてよい語
ALLOWED = set("""steam discord youtube twitter vsync hz city gangsters somasim kasedo epic games xp npc ui ai dlc fps
gpu cpu ctrl shift alt tab esc enter space mod mods url html json png id ok xxx vsop""".split())
# 差し込みやタグの構成をゲームの英語から変えてよい項目。店名は英字のまま組み立てるので、日本語になる部品を使わない形にしてある。
# candidate.header は、ゲームの英語のタグに閉じ忘れがある
OWN_PATTERNS = re.compile(r"\.bizname$|^midwestern-places$|^datetime\.format\.|^ui\.politics\.candidate\.header$")
# 改行の数をゲームの英語から変えてよい項目。構成員を選ぶ画面の題名で、1行が長いと閉じるボタンに重なるため、途中で改行している
OWN_LINES = {"ui.crewinfo.pickone.safehouse", "ui.crewinfo.pickone.biz", "ui.crewinfo.pickone.civic",
             "ui.scavenge.raid.popup.select", "ui.scavenge.select", "ui.grants.target-selector.crew"}
# 途中で折り返さないようにするタグ。日本語は単語の区切りで折り返さないので、訳では自由に使ってよい
NOBR = re.compile(r"</?nobr>")
# 見えないか、画面に出せない文字の種類 (制御文字、書式、未割り当て、結合文字など) と、空白に見えるハングル・壊れた文字の印
INVISIBLE, BLANK_LETTERS = {"Cc", "Cf", "Cn", "Co", "Cs", "Zl", "Zp", "Mn", "Me"}, "\u115f\u1160\u3164\uffa0\ufffd"
# ゲームの英語にある差し込み名のつづり間違い。訳では、ゲームのプログラムが渡している正しい名前を使う
TYPOS = {"chapter.get-plans.oc-start": ("{nane}", "{name}"), "ui.value.prop-none": ("{name}", "{value}")}


def is_name(key: str) -> bool:
    """人名・店名・通り名など。日本語版の項目がなければ、ゲームは英語の項目を使う。"""
    return bool(re.match(r"([a-z]{2}|tut\.newgame)\.(firstname|lastname)", key)) or key.split(".")[0] in coglib.NAME_PARTS or (
        key.endswith(".bizname") and key != "ui.hud.unknown.bizname")


def has_words(en: str) -> bool:
    return bool(re.search(r"[A-Za-z]{2,}", TOKEN.sub("", TAG.sub("", en))))


def unopened(text: str) -> int:
    """開くタグより前にある、閉じるタグの数。"""
    opened, wrong = collections.Counter(), 0
    for close, name in re.findall(r"<(/?)([A-Za-z#]+)[^<>]*>", text.lower()):
        if not close:
            opened[name] += 1
        elif opened[name]:
            opened[name] -= 1
        else:
            wrong += 1
    return wrong


def compare(en: str, ja: str, own_lines: bool = False) -> list[str]:
    """差し込み・タグ・改行・前後の空白が、英語と同じ構成かどうか。"""
    if en.strip() and not ja.strip():
        return ["訳が空"]
    found = []
    if unopened(ja) > unopened(en):
        found.append("閉じるタグが、開くタグより前にある")
    if ja.count("<nobr>") != ja.count("</nobr>"):
        found.append("<nobr> と </nobr> が対になっていない")
    ja = NOBR.sub("", ja)
    for name, pattern in (("差し込み", TOKEN), ("タグ", TAG)):
        a, b = (collections.Counter(pattern.findall(s)) for s in (en, ja))
        if a != b:
            found.append(f"{name}が英語と違う: 足りない {sorted((a - b).elements())} / 余分 {sorted((b - a).elements())}")
    if en.count("\n") != ja.count("\n") and not own_lines:
        found.append(f"改行の数が英語と違う: 英語 {en.count(chr(10))} / 訳 {ja.count(chr(10))}")
    if en.strip():
        for name, pattern in (("前", r"^[ \n]*"), ("後ろ", r"[ \n]*$")):
            if re.search(pattern, en).group() != re.search(pattern, ja).group():
                found.append(f"{name}の空白が英語と違う")
    return found


def wrong_characters(ja: str) -> list[str]:
    found = []
    if re.search(r"[\uff61-\uff9f]", ja):
        found.append("半角カナが入っている")
    if any(c in BLANK_LETTERS or (c != "\n" and unicodedata.category(c) in INVISIBLE) for c in ja):
        found.append("見えない文字か、壊れた文字が入っている")
    if re.search(r"[{}]", TOKEN.sub("", ja)):
        found.append("対になっていない { か } がある (後ろの差し込みが働かなくなる)")
    if re.search(r"[<>\\]", TAG.sub("", ja)):
        found.append("タグになっていない < か >、または \\ がある")
    if odd := sorted({c for c in ja if not in_japanese_set(c)}):
        found.append("日本語の文字ではないもの (簡体字、ハングル、絵文字など): " + "".join(odd))
    return found


def in_japanese_set(char: str) -> bool:
    try:
        return bool(char.encode("euc_jis_2004"))
    except UnicodeEncodeError:
        return False


def notes(en: str, ja: str) -> list[str]:
    found = []
    plain = TOKEN.sub("", TAG.sub("", ja))
    if has_words(en) and not re.search(f"[{JA}]", plain) and re.search(r"[A-Za-z]{3,}", TOKEN.sub("", TAG.sub("", en))):
        found.append("日本語が入っていない")
    if left := [w for w in re.findall(r"[A-Za-z][A-Za-z'\-]{2,}", plain) if w.lower() not in ALLOWED]:
        found.append("英字の語: " + ", ".join(left[:6]))
    if re.search(f"[{JA}][,.!?]|[,!?][{JA}]", plain):
        found.append("半角の句読点がある")
    return found


def check_file(folder: str, suffix: str) -> list[str]:
    """見出し・言語の印など、ファイルそのものの形。"""
    path = os.path.join(folder, f"ja{suffix}.txt")
    with open(path, "rb") as f:
        raw = f.read()
    found = []
    try:
        text = raw.decode("utf-8")
    except UnicodeDecodeError as e:
        sys.exit(f"誤り ja{suffix}.txt: UTF-8 で保存する ({e})")
    if "\r" in text or text.startswith("\ufeff"):
        found.append("改行は LF、BOM なしで保存する")
    lines = text.split("\n")
    if lines[0].split("\t")[2:] != [MARK]:
        found.append(f"1行目の3列目に {MARK} がない")
    if sorted(line for line in lines if line.startswith("__")) != ["__id\tja"] + ([] if suffix else ["__name\t日本語"]):
        found.append("「__id<タブ>ja」の行を1つ入れる。ja.txt には「__name<タブ>日本語」の行も1つ入れる")
    for number, line in enumerate(lines[1:], 2):
        if not line:
            continue
        key, tab, value = line.partition("\t")
        if not tab or "\t" in value:
            found.append(f"{number}行目: 「キー<タブ>訳」の形になっていない: {line[:60]}")
        elif not key or key.startswith(";"):
            found.append(f"{number}行目: キーがない: {line[:60]}")
        elif value.startswith('"') and coglib.encode_value(coglib.decode_value(value)) != value:
            found.append(f"{number}行目: 訳が半角の \" で始まるため、最後の1文字が消える: {line[:60]}")
    return found


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--missing")
    ap.add_argument("--notes", action="store_true")
    ap.add_argument("--dir", default=os.path.join(ROOT, "translation"))
    args = ap.parse_args()

    errors = [f"ja{suffix}.txt: {x}" for suffix in coglib.SUFFIXES for x in check_file(args.dir, suffix)]
    english, japanese = {}, {}
    for table, folder, language in ((english, coglib.find_loc_dir(), "en"), (japanese, args.dir, "ja")):
        for file, key, _, value in coglib.load_language(folder, language):
            table.setdefault(key, []).append((file, value))

    remarks = []
    for key, values in japanese.items():
        source = english.get(key)
        if source is None:
            errors.append(f"{key}: ゲームの英語にないキー")
            continue
        if key in TYPOS:
            source = [(file, en.replace(*TYPOS[key])) for file, en in source]
        if len({file for file, _ in values}) > 1:
            errors.append(f"{key}: 2つ以上のファイルに分かれている")
        for n, (file, ja) in enumerate(values):
            place = f"ja{file}.txt {key}" + (f" ({n + 1}番目)" if len(values) > 1 else "")
            errors += [f"{place}: {x}" for x in wrong_characters(ja)]
            if OWN_PATTERNS.search(key):
                if key.startswith("datetime.format.") and sorted(TOKEN.findall(ja)) != sorted(["{month}", "{day}"] + ["{year}"] * (".l." in key)):
                    errors.append(f"{place}: 日付の部品 {{year}} {{month}} {{day}} が足りないか、違う")
                errors += [f"{place}: 一覧 {name} がない" for name in re.findall(r"\{#([^{}]+)\}", ja) if name not in english]
            elif len(values) == len(source):
                errors += [f"{place}: {x}" for x in compare(source[n][1], ja, key in OWN_LINES)]
                remarks += [f"{place}: {x}" for x in notes(source[n][1], ja)]
        if len(values) != len(source) and not OWN_PATTERNS.search(key):
            errors.append(f"{key}: 候補の数が英語と違う: 英語 {len(source)} / 訳 {len(values)} (同じキーの行が重複していないか)")

    missing = [(file, key, en) for key, values in english.items() if key not in japanese and not is_name(key)
               for file, en in values if has_words(en)]
    if missing and not args.missing:
        errors.append(f"訳のない項目が {len(missing)}件ある。英語で表示される (一覧は --missing で書き出せる): " + ", ".join(key for _, key, _ in missing[:8]))
    if args.missing:
        os.makedirs(os.path.dirname(os.path.abspath(args.missing)), exist_ok=True)
        with open(args.missing, "w", encoding="utf-8", newline="\n") as f:
            f.writelines(f"en{file}.txt\t{key}\t{coglib.encode_value(en)}\n" for file, key, en in missing)

    for title, items in (("誤り", errors), ("注意", remarks if args.notes else [])):
        for item in items:
            print(title, item)
    print(f"訳 {sum(map(len, japanese.values()))}件 / 誤り {len(errors)}件 / 注意 {len(remarks)}件 / 訳のない項目 {len(missing)}件")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
