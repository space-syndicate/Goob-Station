import glob
import re

files = glob.glob("Resources/Maps/**/*.yml", recursive=True) + glob.glob("Resources/Maps/.*.yml")
changed = 0

for path in sorted(set(files)):
    with open(path, "r", encoding="utf-8") as f:
        text = f.read()

    if "proto: MachineMaterialSilo" not in text:
        continue

    new_text, count = re.subn(
        r"(- proto: MachineMaterialSilo\b(?:(?!^- proto:)[\s\S])*?)(^    - type: DeviceLinkSource\b(?:\n      .*)*)",
        r"\1",
        text,
        flags=re.MULTILINE
    )

    if count > 0 and new_text != text:
        with open(path, "w", encoding="utf-8") as f:
            f.write(new_text)
        changed += 1
        print(f"Очищено: {path}")

print(f"Готово! Обновлено карт: {changed}")