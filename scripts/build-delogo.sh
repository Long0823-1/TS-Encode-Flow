#!/usr/bin/env bash
# Linux用ロゴ消し部品をビルドする。
#   AvsPipe       : AviSynthスクリプトを評価してy4mを標準出力へ流すホスト
#   libDelogoHD.so: LGDから透過ロゴを逆算除去するAviSynthプラグイン（DelogoHD互換）
# Usage: scripts/build-delogo.sh [CMツールフォルダー]  (既定: ~/tools/cm-linux)
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
CM_SRC="${1:-${CM_TOOLS_DIR:-$HOME/tools/cm-linux}}"
OUT="build/native/Release"
mkdir -p "$OUT"
INC="third_party/CmLogo/extras"
if [ ! -f "$CM_SRC/bin/libavisynth.so" ]; then
  echo "エラー: $CM_SRC/bin/libavisynth.so がありません。先にCMツールをビルドしてください。" >&2
  exit 1
fi
echo "== AvsPipe をビルド =="
gcc -O2 -I "$INC" -o "$OUT/AvsPipe" native/avs/AvsPipe.c -L"$CM_SRC/bin" -lavisynth -Wl,-rpath,'$ORIGIN'
echo "== libDelogoHD.so をビルド =="
gcc -O2 -fPIC -shared -I "$INC" -o "$OUT/libDelogoHD.so" native/delogo/DelogoHD.c -lm
ls -l "$OUT/AvsPipe" "$OUT/libDelogoHD.so"
