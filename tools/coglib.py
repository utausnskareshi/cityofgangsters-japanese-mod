"""City of Gangsters の言語ファイルを読み書きするための共通処理。

ゲーム本体の読み込み規則に合わせている:
  * 1 行目は見出しとして無視される
  * タブ区切りの 1 列目がキー、2 列目が値
  * 値が " で始まる場合は前後の 1 文字を外し、"" を " に戻す
  * 文字としての \\n は改行になる
  * 同じキーが複数行あると「ランダムに選ばれる候補」になる
"""
from __future__ import annotations

import os
import re
import sys

SUFFIXES = ("", "2", "tut")  # en.txt / en2.txt / entut.txt


# 店名・通り名・ギャング名などを英字のまま組み立てるための部品 (キーの最初の . まで)。
# 日本語版の項目を作らなければ、ゲームは英語の項目を使う。
NAME_PARTS = frozenset("""
letter lowercase eth-city club-names industrial-adj hotel geographic-features biz-names-one number cardinals
midwestern-places flower-names hat-shop car-repair-name car-adj urban-features zodiac-signs generic-biz-endings
sandwich-rest storage candy-store hardware-name grocery-stores textile-name colors metal-names misc-names-colored
shoe-store candy-name cannery-name concrete-name bowling-alley-name bakery-name deli-name bookstore-name cafe-name
steel-mill-name sawmill-name meat-packing-name biz-butcher-name laundry-name painters-name forge-name
lumber-yard-name carshop-name cardealer-name taxi-name tire-name truck-repair-name gas-station tree-names
rest-fixture union-adj funeral-home furniture-store pawn-shop lunch-rest glass-name flower-shop newsstand
drug-store-one tobacconist-name printer-name metalsmith-name mason-name region directions union-noun jeweler
drug-store-two construction-name pool-hall rail-station store-names other-store buffet-rest generic-ind-endings
consrruction-name pattern-one-name-biz pattern-full-name pattern-two-name-biz pattern-three-letters
pattern-double-amp pattern-initials pattern-possessive pattern-possessive-first streets city-icon
""".split())


def find_loc_dir() -> str:
    """ゲームの Loc フォルダを返す (環境変数 COG_GAME_DIR で指定できる)。"""
    given = os.environ.get("COG_GAME_DIR")
    loc = os.path.join(given or r"C:\Program Files\Epic Games\CityofGangsters", "CoG_Data", "StreamingAssets", "Loc")
    if os.path.isfile(os.path.join(loc, "en.txt")):
        return loc
    if given:
        sys.exit(f"環境変数 COG_GAME_DIR の場所に City of Gangsters がありません: {given}")
    sys.exit("City of Gangsters が見つかりません。環境変数 COG_GAME_DIR に場所を設定してください。")


def decode_value(raw: str) -> str:
    v = raw.replace("\\n", "\n").replace("\\r", "\r")
    if v.startswith('"') and len(v) > 2:
        v = v[1:-1].replace('""', '"')
    return v


def encode_value(value: str) -> str:
    """decode_value で元に戻る形にする。"""
    v = value.replace("\r\n", "\n").replace("\n", "\\n")
    if "\t" in v:
        raise ValueError("値にタブは使えません: " + v[:60])
    if v.startswith('"'):
        v = '"' + v.replace('"', '""') + '"'
    return v


def parse_loc_file(path: str) -> list[tuple[str, str]]:
    """(キー, 値) を出現順に返す。"""
    with open(path, encoding="utf-8-sig", newline="") as f:
        text = f.read()
    rows, index = [], 0
    for line in re.split(r"\r\n|\n|\r", text):
        if not line:
            continue
        if index:
            cells = line.split("\t")
            if len(cells) >= 2:
                rows.append((decode_value(cells[0]), decode_value(cells[1])))
        index += 1
    return rows


def load_language(loc_dir: str, lang: str) -> list[tuple[str, str, int, str]]:
    """(ファイル種別, キー, 候補番号, 値) を返す。見出し行とコメント行は除く。"""
    counts: dict[str, int] = {}
    out = []
    for suffix in SUFFIXES:
        for key, value in parse_loc_file(os.path.join(loc_dir, f"{lang}{suffix}.txt")):
            if not key or key.startswith(";") or key in ("__id", "__name"):
                continue
            n = counts.get(key, 0)
            counts[key] = n + 1
            out.append((suffix, key, n, value))
    return out
