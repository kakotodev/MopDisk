#!/usr/bin/env bash
# Regénère ntfs-small.img.gz (Linux, paquet ntfs-3g, droits root pour FUSE).
# Le contenu doit rester synchronisé avec MftScannerTests.
set -euo pipefail
img=$(mktemp --suffix=.img); mnt=$(mktemp -d)
truncate -s 4M "$img"
mkntfs -F -q -f -L fixture "$img"
ntfs-3g "$img" "$mnt"
cd "$mnt"
mkdir -p docs/sub/deep "été ünïcode" big empty
yes "MopDisk" | head -c 300000 > big/blob.bin
echo small > docs/a.txt
head -c 3000 /dev/zero > docs/sub/b.dat
for i in $(seq 1 120); do echo "file $i" > "docs/sub/deep/f$i.txt"; done
yes "cafe" | head -c 12345 > "été ünïcode/café.bin"
truncate -s 1M big/sparse.bin
echo x > docs/link_src.txt
# 60 liens physiques : force des enregistrements d'extension dans la MFT.
for i in $(seq 1 60); do ln docs/link_src.txt "docs/sub/hardlink_with_a_long_name_to_overflow_the_record_$i.txt"; done
rm docs/sub/deep/f120.txt   # un enregistrement supprimé (non utilisé)
cd - >/dev/null
umount "$mnt"
gzip -9 -c "$img" > "$(dirname "$0")/ntfs-small.img.gz"
rm -f "$img"; rmdir "$mnt"
