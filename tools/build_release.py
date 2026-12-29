"""配布用のファイルを dist/ に作る。

  dist/CityOfGangstersJP-v<版>.zip  日本語化ツール (必要なものをすべて含む1つの exe)、README、ライセンス
  dist/SHA256SUMS.txt               zip と exe の SHA-256 (sha256sum -c で確かめられる形式)
  dist/release-notes.md             GitHub の Release の説明欄に貼る文章

使い方: python -I tools/build_release.py [--allow-dirty]
  --allow-dirty  コミットしていない変更があっても作る (できた zip は、どのコミットとも対応しない)

必要なもの: Windows、.NET 10 SDK、Git、インストール済みの City of Gangsters。
ゲームは、中で動く DLL のビルドと、訳の検査のために読むだけで、変更しない。ゲームのファイルは zip に入らない。
同じコミットと同じ .NET SDK からは、同じ zip ができる。
できた exe は、偽のゲームのフォルダで日本語化と復元を試してから zip に入れる。
作業は dist.tmp/ で行い、すべて成功したときだけ dist/ に移す。dist/ のほかのファイルには触らない。
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
import zipfile
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))  # -I で動かすと、同じフォルダのスクリプトを読み込めない
import coglib  # noqa: E402

NAME = "CityOfGangstersJP"
EXE = NAME + ".exe"
DIST, STAGE, PUBLISH = ROOT / "dist", ROOT / "dist.tmp", ROOT / "publish"
CORE, PATCHER = ROOT / "src" / f"{NAME}.Core", ROOT / "src" / f"{NAME}.Patcher"
PROJECT = PATCHER / f"{NAME}.Patcher.csproj"
DOCS = ROOT / "docs" / "dist"
MIN_EXE_SIZE = 50_000_000  # .NET を含む exe は約 80 MB。数 MB しかなければ、.NET が入っていない
EXPECTED_PAYLOAD = {
    "CoG_Data/Managed/CityOfGangstersJP.dll", "CoG_Data/StreamingAssets/Loc/ja.txt",
    "CoG_Data/StreamingAssets/Loc/ja2.txt", "CoG_Data/StreamingAssets/Loc/jatut.txt",
    "CityOfGangstersJP/README.txt", "CityOfGangstersJP/fonts/NotoSansJP-Bold.otf",
    "CityOfGangstersJP/fonts/NotoSansJP-Regular.otf", "CityOfGangstersJP/fonts/NotoSerifJP-Bold.otf",
    "CityOfGangstersJP/fonts/OFL.txt",
}
# exe に入っている .NET のライセンス文と、zip の licenses フォルダでの名前。README.txt に、どれがどの部分のものかを書いてある
RUNTIME_LICENSES = {
    "Microsoft.NETCore.App.Runtime.win-x64": {
        "LICENSE.TXT": "dotnet-runtime-LICENSE.txt",
        "THIRD-PARTY-NOTICES.TXT": "dotnet-runtime-THIRD-PARTY-NOTICES.txt"},
    "Microsoft.WindowsDesktop.App.Runtime.win-x64": {"LICENSE": "dotnet-windowsdesktop-LICENSE.txt"},
}
# 次の2つはランタイムのパッケージになく、SDK にある。.NET の一部は MIT ではなく .NET Library License:
# https://github.com/dotnet/core/blob/main/license-information-windows.md
LIBRARY_LICENSE, LIBRARY_LICENSE_TITLE = "dotnet-library-LICENSE.txt", "MICROSOFT .NET LIBRARY"
WPF_NOTICES = "dotnet-windowsdesktop-THIRD-PARTY-NOTICES.txt"


def fail(message: str) -> None:
    sys.exit(f"build_release: {message}")


def run(*cmd: str) -> None:
    print(">", " ".join(cmd), flush=True)
    code = subprocess.run(cmd, cwd=ROOT).returncode
    if code:
        fail(f"{cmd[0]} が失敗しました (終了コード {code})")


def output(*cmd: str) -> str:
    result = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True, encoding="utf-8")
    if result.returncode:
        fail(f"{' '.join(cmd)} が失敗しました: {(result.stderr or result.stdout).strip()}")
    return result.stdout.strip()


def version() -> str:
    match = re.search(r"<Version>(\d+\.\d+\.\d+)</Version>", (ROOT / "Directory.Build.props").read_text(encoding="utf-8"))
    return match.group(1) if match else fail("Directory.Build.props に <Version> がありません")


def source_state(allow_dirty: bool) -> tuple[str, int]:
    """ビルドするコミットと、その作者の日時 (1970年からの秒数)。作者の日時は、コミットの説明だけを直しても変わらない。"""
    commit = output("git", "rev-parse", "HEAD")
    if dirty := output("git", "status", "--porcelain"):
        if not allow_dirty:
            fail("コミットしていない変更があります。コミットするか、--allow-dirty を付けてください。\n" + dirty)
        print("注意: コミットしていない変更を含めて作ります", flush=True)
    # 改行だけの違いは git status に出ないが、埋め込むファイルやデバッグ情報が変わり、同じ exe にならない
    if crlf := re.findall(r"^i/lf +w/(?:crlf|mixed)[^\t]*\t(.+)$", output("git", "ls-files", "--eol", "src", "translation", "assets", "docs"), re.M):
        fail(f"改行が CRLF になっているファイルがあります。LF に直してください: {', '.join(crlf)}")
    return commit, int(output("git", "log", "-1", "--format=%at"))


def check_tested_game() -> None:
    """ツールが「動作を確認したバージョン」と見分けるための値が、ビルドと訳の検査に使うゲームと合っていること。"""
    game = Path(coglib.find_loc_dir()).parents[2]
    expected = re.findall(r'\["([^"]+)"\] = "([0-9a-f]{64})"', (CORE / "TestedGame.cs").read_text(encoding="utf-8"))
    if not expected:
        fail("TestedGame.cs から、動作を確認したゲームの値を読み取れません")
    if odd := [name for name, value in expected if sha256((game / name).read_bytes()) != value]:
        fail(f"インストールされているゲームが、動作を確認したバージョンと違います (TestedGame.cs): {', '.join(odd)}\n"
             "ゲームが更新されたときは、動作を確かめてから TestedGame.cs を書き直してください。")


def remove_tree(path: Path) -> None:
    if path.exists():
        try:
            shutil.rmtree(path)
        except OSError as e:
            fail(f"{path} を消せません: {e} (中のファイルを開いているか、{EXE} が動いていませんか)")


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def check_publish() -> Path:
    files = sorted(p.name for p in PUBLISH.iterdir())
    if files != [EXE]:
        fail(f"publish/ に {EXE} 以外のファイルがあります: {', '.join(files)}")
    exe = PUBLISH / EXE
    if exe.stat().st_size < MIN_EXE_SIZE:
        fail(f"{EXE} が小さすぎます ({exe.stat().st_size} バイト)。.NET が入っていません")
    with zipfile.ZipFile(PATCHER / "obj" / "payload.zip") as z:
        payload = {info.filename: z.read(info) for info in z.infolist()}
    if set(payload) != EXPECTED_PAYLOAD:
        fail(f"exe に埋め込んだファイルが予定と違います: {sorted(set(payload) ^ EXPECTED_PAYLOAD)}")
    for suffix in ("", "2", "tut"):
        if payload[f"CoG_Data/StreamingAssets/Loc/ja{suffix}.txt"] != (ROOT / "translation" / f"ja{suffix}.txt").read_bytes():
            fail(f"exe に埋め込んだ ja{suffix}.txt が translation/ と違います")
    plugin = payload[f"CoG_Data/Managed/{NAME}.dll"]
    check_entry_point(plugin)
    check_no_local_paths(plugin)
    return exe


def check_entry_point(plugin: bytes) -> None:
    """ツールがゲームの起動設定に書き足す名前が、プラグインに本当にあること。違っていても、ゲームは何も言わずに、プラグインなしで動く。"""
    method = re.search(r'\\"className\\":\\"(\w+)\\",\\"methodName\\":\\"(\w+)\\"', (CORE / "StartupLists.cs").read_text(encoding="utf-8"))
    names = [NAME, *method.groups()] if method else fail("StartupLists.cs から、プラグインの入口の名前を読み取れません")
    if lost := [name for name in names if b"\0" + name.encode() + b"\0" not in plugin]:
        fail(f"プラグインに、起動時に呼び出す名前がありません: {', '.join(lost)}")


def check_no_local_paths(plugin: bytes) -> None:
    """ビルドした PC のフォルダ名やユーザー名が、配布するファイルに残っていないこと。"""
    names = {str(ROOT), str(ROOT).replace("\\", "/"), os.path.expanduser("~")}
    built = {"ゲーム用 DLL": plugin}
    for part in ("Core", "Patcher"):
        dll = f"{NAME}.Core.dll" if part == "Core" else f"{NAME}.dll"
        built[dll] = (PATCHER / "bin" / "Release" / "net10.0-windows" / "win-x64" / dll).read_bytes()
    for label, data in built.items():
        for name in names:
            if name.encode("utf-8").lower() in data.lower() or name.encode("utf-16-le").lower() in data.lower():
                fail(f"{label} に、この PC のフォルダ名が入っています")
        # デバッグ情報は圧縮して埋め込まれていて、中のパスは「/_/src/…」になっているはず。ドライブ名から始まるパスがあれば、この PC のもの
        for mark in re.finditer(b"MPDB", data):
            try:
                symbols = zlib.decompressobj(-zlib.MAX_WBITS).decompress(data[mark.end() + 4:])
            except zlib.error:
                continue  # たまたま同じ4文字だった
            if re.search(rb"\x02[A-Za-z]:", symbols):
                fail(f"{label} のデバッグ情報に、この PC のフォルダ名が入っています")


def check_game_not_running() -> None:
    """日本語化ツールはゲームの起動中は何もしないので、最後の動作の確認が必ず失敗する。先に確かめて、待ち時間を省く。"""
    if b"cog.exe" in subprocess.run(["tasklist", "/FI", "IMAGENAME eq CoG.exe", "/FO", "CSV", "/NH"], capture_output=True).stdout.lower():
        fail("City of Gangsters が起動しています。終了してから、もう一度実行してください。")


def snapshot(folder: Path) -> dict[str, str]:
    return {p.relative_to(folder).as_posix(): sha256(p.read_bytes()) if p.is_file() else "" for p in folder.rglob("*")}


def try_on_fake_game(exe: Path) -> None:
    """偽のゲームのフォルダで、日本語化 → 復元を行い、元どおりになることを確かめる。"""
    with tempfile.TemporaryDirectory(prefix="cogjp-test-") as temp:
        game, user = Path(temp) / "Epic 模擬" / "CityofGangsters", Path(temp) / "user"
        files = {
            "CoG.exe": "MZ",
            "CoG_Data/ScriptingAssemblies.json": '{"names":["UnityEngine.dll","Assembly-CSharp.dll"],"types":[2,16]}',
            "CoG_Data/RuntimeInitializeOnLoads.json":
                '{"root":[{"assemblyName":"Assembly-CSharp","nameSpace":"","className":"A","methodName":"B","loadTypes":0,"isUnityClass":false}]}',
            "CoG_Data/Managed/Assembly-CSharp.dll": "dll",
            "CoG_Data/StreamingAssets/Loc/en.txt": "KEY\tVALUE\r\n__id\ten\r\n",
        }
        settings = {"prefs-epic/settings.txt": "{\n game {height 900 width 1600}\n enabledmods []}"}
        for folder, contents in ((game, files), (user, settings)):
            for name, text in contents.items():
                (folder / name).parent.mkdir(parents=True, exist_ok=True)
                (folder / name).write_bytes(text.encode("utf-8"))
        before = snapshot(Path(temp))
        for command, expected in (("--status", 0), ("--apply", 0), ("--status", 10), ("--restore", 0), ("--status", 0)):
            code = subprocess.run([str(exe), command, "--game-dir", str(game), "--user-data-dir", str(user)], timeout=180).returncode
            if code != expected:
                fail(f"{EXE} {command} の終了コードが {code} でした (予定は {expected})。"
                     f"1 は失敗 (ゲームの起動中など)、5 はツールがすでに起動中。詳しくは %TEMP%\\{NAME}-patcher.log")
            if command == "--apply" and "langid ja" not in (user / "prefs-epic/settings.txt").read_text(encoding="utf-8"):
                fail("日本語化しても、言語の設定が日本語になりません")
        if snapshot(Path(temp)) != before:
            fail("「元に戻す」で、元の状態に戻りません")
    print("できた exe で、日本語化と復元を確認しました", flush=True)


def dotnet_licenses() -> dict[str, Path]:
    """exe に入れた .NET のライセンス文。使ったランタイムと SDK の版に合わせて探す。"""
    assets = json.loads((PATCHER / "obj" / "project.assets.json").read_text(encoding="utf-8"))
    versions = {dep["name"]: dep["version"].strip("[]").split(",")[0].strip()
                for framework in assets["project"]["frameworks"].values() for dep in framework.get("downloadDependencies", [])}
    found = {}
    for package, files in RUNTIME_LICENSES.items():
        if package not in versions:
            fail(f"{package} が見つかりません (.NET を含めてビルドしていますか)")
        for source, name in files.items():
            found[name] = Path(assets["project"]["restore"]["packagesPath"]) / package.lower() / versions[package] / source
    properties = ("NetCoreRoot", "NETCoreSdkVersion")
    answer = json.loads(output("dotnet", "msbuild", str(PROJECT), *(f"-getProperty:{p}" for p in properties)))["Properties"]
    root = Path(answer["NetCoreRoot"])
    found[LIBRARY_LICENSE] = root / "LICENSE.txt"
    found[WPF_NOTICES] = (root / "sdk" / answer["NETCoreSdkVersion"] / "Sdks" / "Microsoft.NET.Sdk.WindowsDesktop" / "THIRD-PARTY-NOTICES.TXT")
    for path in found.values():
        if not path.is_file():
            fail(f"ライセンス文がありません: {path}")
    if LIBRARY_LICENSE_TITLE not in found[LIBRARY_LICENSE].read_text(encoding="utf-8-sig"):
        fail(f"{found[LIBRARY_LICENSE]} は .NET Library License ではありません")
    return found


def windows_text(path: Path) -> bytes:
    """メモ帳などで開きやすいよう、BOM 付き・改行 CRLF にする。"""
    return b"\xef\xbb\xbf" + path.read_text(encoding="utf-8").replace("\r\n", "\n").replace("\n", "\r\n").encode("utf-8")


def write_zip(target: Path, entries: dict[str, bytes], epoch: int) -> None:
    """並び順と日付を固定し、同じ内容からは同じ zip ができるようにする。"""
    date_time = time.gmtime(max(epoch, 315532800))[:6]  # zip の日付は1980年から
    with zipfile.ZipFile(target, "w") as z:
        for name in sorted(entries):
            info = zipfile.ZipInfo(name, date_time)
            info.compress_type, info.create_system = zipfile.ZIP_DEFLATED, 3
            info.external_attr = (0o100755 if name.endswith(".exe") else 0o100644) << 16
            z.writestr(info, entries[name], compresslevel=9)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--allow-dirty", action="store_true")
    args = ap.parse_args()

    check_game_not_running()
    ver = version()
    commit, epoch = source_state(args.allow_dirty)
    check_tested_game()
    run(sys.executable, "-X", "utf8", str(ROOT / "tools" / "check_translation.py"))
    # 前のビルドの結果を使い回さない。日付の古いファイルに差し替えたとき、作り直されないことがある
    for old in [PUBLISH, *ROOT.glob("src/*/bin"), *ROOT.glob("src/*/obj")]:
        remove_tree(old)
    run("dotnet", "publish", str(PROJECT), "-c", "Release", "-o", str(PUBLISH), "-nologo")
    exe = check_publish()
    try_on_fake_game(exe)

    remove_tree(STAGE)
    STAGE.mkdir()
    folder = f"{NAME}-v{ver}"  # ゲームのフォルダに作る CityOfGangstersJP と区別できる名前にする
    entries = {
        f"{folder}/{EXE}": exe.read_bytes(),
        f"{folder}/README.txt": windows_text(DOCS / "README.txt"),
        f"{folder}/LICENSE.txt": windows_text(ROOT / "LICENSE"),
        f"{folder}/licenses/NotoFonts-OFL.txt": windows_text(ROOT / "assets" / "fonts" / "OFL.txt"),
    }
    entries.update({f"{folder}/licenses/{name}": path.read_bytes() for name, path in dotnet_licenses().items()})
    zip_path = STAGE / f"{folder}.zip"
    write_zip(zip_path, entries, epoch)

    hashes = {"ZIP": sha256(zip_path.read_bytes()), "EXE": sha256(entries[f"{folder}/{EXE}"])}
    (STAGE / "SHA256SUMS.txt").write_text(
        f"{hashes['ZIP']}  {zip_path.name}\n{hashes['EXE']}  {folder}/{EXE}\n", encoding="utf-8", newline="\n")
    notes = (ROOT / "docs" / "release-notes.md").read_text(encoding="utf-8")
    for mark, value in (("VERSION", ver), ("ZIP_SHA256", hashes["ZIP"]), ("EXE_SHA256", hashes["EXE"])):
        notes = notes.replace("{" + mark + "}", value)
    (STAGE / "release-notes.md").write_text(notes, encoding="utf-8", newline="\n")

    DIST.mkdir(exist_ok=True)
    for new in STAGE.iterdir():
        new.replace(DIST / new.name)
    STAGE.rmdir()
    print(f"v{ver} を作りました (コミット {commit[:10]})  {zip_path.name}: {(DIST / zip_path.name).stat().st_size / 1e6:.1f} MB")
    print((DIST / "SHA256SUMS.txt").read_text(encoding="utf-8"))
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
