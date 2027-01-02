#!/usr/bin/env bash
# wwwroot/images/divan klasörüne konan PNG/JPG görselleri kırpar ve WebP'ye çevirir.
# og-cover 1200x630 JPG olur, sol yarısına DİVAN başlığı yazılır.
# Asıl dosyalar silinmez, proje kökündeki gorsel-asillari klasörüne taşınır (git'e girmez).
set -euo pipefail
cd "$(dirname "$0")/.."
K=wwwroot/images/divan; A=gorsel-asillari
command -v magick >/dev/null || { echo "ImageMagick (magick) kurulu değil."; exit 1; }
mkdir -p "$A"

boyut() {
    case "$1" in
        oyunhane|projeler|hatiralar|yazilar|senaryo-*) echo 960x540 ;;
        mubareze|sudoku|og-cover) echo 1200x630 ;;
        cografya-*) echo 1600x900 ;;
        kategori-*|404) echo 1200x675 ;;
        hakkimda-banner) echo 1800x600 ;;
        vahap) echo 480x480 ;;
    esac
}

shopt -s nullglob nocaseglob
n=0
for f in "$K"/*.png "$K"/*.jpg "$K"/*.jpeg; do
    dosya=$(basename "$f"); ad=${dosya%.*}
    b=$(boyut "$ad")
    if [ -z "$b" ]; then echo "ATLANDI  $dosya (bu adı site kullanmıyor)"; continue; fi
    [ "$ad" = og-cover ] && [ -f "$A/og-cover.hazir" ] && [ "$(cat "$A/og-cover.hazir")" = "$(sha256sum "$f" | cut -d' ' -f1)" ] && continue

    gecici=$(mktemp -d)
    magick "$f" -auto-orient -resize "$b^" -gravity center -extent "$b" -strip "$gecici/r.png"
    if [ "$ad" = og-cover ]; then
        # Başlık ve altındaki koyu geçiş hazır bir katmandır
        magick "$gecici/r.png" araclar/divan-baslik.png -composite -quality 88 "$gecici/cikti.jpg"
        cikti="$K/og-cover.jpg"
    else
        magick "$gecici/r.png" -quality 80 "$gecici/cikti.webp"
        cikti="$K/$ad.webp"
    fi
    mv --backup=numbered "$f" "$A/$dosya"
    mv "$gecici"/cikti.* "$cikti"
    [ "$ad" = og-cover ] && sha256sum "$cikti" | cut -d' ' -f1 > "$A/og-cover.hazir"
    rm -r "$gecici"
    echo "HAZIR    $cikti ($(du -h "$cikti" | cut -f1))"; n=$((n + 1))
done

echo "$n görsel hazırlandı."
eksik=()
for ad in oyunhane projeler hatiralar yazilar mubareze sudoku og-cover senaryo-{plevne,viyana,mohac} \
          cografya-{sarp-gecit,bataklik,puslu-vadi,acik-bozkir} \
          kategori-{hikmet-ahlak,hikmet-dusunce,dini-hikmetli-yazilar,tefekkur} hakkimda-banner 404 vahap; do
    bulunan=("$K/$ad".*); [ ${#bulunan[@]} -gt 0 ] || eksik+=("$ad")
done
[ -s "$K/hakkimda-tr.md" ] || eksik+=("hakkimda-tr.md")
[ ${#eksik[@]} -eq 0 ] && echo "Eksik yok." || echo "Eksikler: ${eksik[*]}"
