#!/usr/bin/env bash
set -euo pipefail

usage() {
  cat <<'EOF'
Batch merge raw image + grayscale alpha mask into transparent PNGs.

Expected default naming:
  cannon_raw.jpg
  cannon_alpha.jpg
Result:
  cannon.png

Usage:
  Tools/SpriteExtract/merge_alpha_pairs.sh [options]

Options:
  --input-dir DIR       Directory containing raw/alpha pairs. Default: .
  --output-dir DIR      Directory for output PNGs. Default: same as input-dir
  --raw-suffix TEXT     Raw filename suffix before extension. Default: _raw
  --alpha-suffix TEXT   Alpha filename suffix before extension. Default: _alpha
  --recursive           Scan subdirectories recursively
  --overwrite           Replace existing PNG outputs
  --dry-run             Print planned work without running ffmpeg
  --help                Show this message

Notes:
  - White in the alpha image means opaque; black means transparent.
  - Raw and alpha images must have identical dimensions.
  - Requires ffmpeg and ffprobe.
EOF
}

input_dir="."
output_dir=""
raw_suffix="_raw"
alpha_suffix="_alpha"
recursive=0
overwrite=0
dry_run=0

while [[ $# -gt 0 ]]; do
  case "$1" in
    --input-dir)
      input_dir="${2:?missing value for --input-dir}"
      shift 2
      ;;
    --output-dir)
      output_dir="${2:?missing value for --output-dir}"
      shift 2
      ;;
    --raw-suffix)
      raw_suffix="${2:?missing value for --raw-suffix}"
      shift 2
      ;;
    --alpha-suffix)
      alpha_suffix="${2:?missing value for --alpha-suffix}"
      shift 2
      ;;
    --recursive)
      recursive=1
      shift
      ;;
    --overwrite)
      overwrite=1
      shift
      ;;
    --dry-run)
      dry_run=1
      shift
      ;;
    --help|-h)
      usage
      exit 0
      ;;
    *)
      echo "Unknown argument: $1" >&2
      usage >&2
      exit 2
      ;;
  esac
done

if ! command -v ffmpeg >/dev/null 2>&1; then
  echo "ffmpeg not found in PATH." >&2
  exit 1
fi

if ! command -v ffprobe >/dev/null 2>&1; then
  echo "ffprobe not found in PATH." >&2
  exit 1
fi

if [[ ! -d "$input_dir" ]]; then
  echo "Input directory does not exist: $input_dir" >&2
  exit 1
fi

if [[ -z "$output_dir" ]]; then
  output_dir="$input_dir"
fi

mkdir -p "$output_dir"

find_args=("$input_dir")
if [[ "$recursive" -eq 0 ]]; then
  find_args+=("-maxdepth" "1")
fi
find_args+=("-type" "f")

count_total=0
count_ok=0
count_skipped=0

while IFS= read -r -d '' raw_path; do
  raw_dir="$(dirname "$raw_path")"
  raw_file="$(basename "$raw_path")"
  raw_stem="${raw_file%.*}"

  if [[ "$raw_stem" != *"$raw_suffix" ]]; then
    continue
  fi

  ((count_total+=1))

  base_name="${raw_stem%"$raw_suffix"}"
  rel_dir="${raw_dir#"$input_dir"}"
  rel_dir="${rel_dir#/}"

  alpha_candidates=()
  while IFS= read -r -d '' alpha_path; do
    alpha_candidates+=("$alpha_path")
  done < <(find "$raw_dir" -maxdepth 1 -type f \( \
    -iname "${base_name}${alpha_suffix}.png" -o \
    -iname "${base_name}${alpha_suffix}.jpg" -o \
    -iname "${base_name}${alpha_suffix}.jpeg" -o \
    -iname "${base_name}${alpha_suffix}.webp" -o \
    -iname "${base_name}${alpha_suffix}.bmp" -o \
    -iname "${base_name}${alpha_suffix}.tif" -o \
    -iname "${base_name}${alpha_suffix}.tiff" \
  \) -print0)

  if [[ "${#alpha_candidates[@]}" -eq 0 ]]; then
    echo "Skip: missing alpha for $raw_path" >&2
    ((count_skipped+=1))
    continue
  fi

  if [[ "${#alpha_candidates[@]}" -gt 1 ]]; then
    echo "Skip: multiple alpha candidates for $raw_path" >&2
    printf '  %s\n' "${alpha_candidates[@]}" >&2
    ((count_skipped+=1))
    continue
  fi

  alpha_path="${alpha_candidates[0]}"

  raw_size="$(ffprobe -v error -select_streams v:0 -show_entries stream=width,height -of csv=p=0:s=x "$raw_path")"
  alpha_size="$(ffprobe -v error -select_streams v:0 -show_entries stream=width,height -of csv=p=0:s=x "$alpha_path")"

  if [[ "$raw_size" != "$alpha_size" ]]; then
    echo "Skip: size mismatch for $raw_path and $alpha_path ($raw_size vs $alpha_size)" >&2
    ((count_skipped+=1))
    continue
  fi

  out_dir="$output_dir"
  if [[ "$recursive" -eq 1 && -n "$rel_dir" ]]; then
    out_dir="$output_dir/$rel_dir"
    mkdir -p "$out_dir"
  fi

  out_path="$out_dir/${base_name}.png"

  if [[ -f "$out_path" && "$overwrite" -eq 0 ]]; then
    echo "Skip: output exists $out_path (use --overwrite to replace)" >&2
    ((count_skipped+=1))
    continue
  fi

  echo "Merge: $raw_path + $alpha_path -> $out_path"

  if [[ "$dry_run" -eq 1 ]]; then
    ((count_ok+=1))
    continue
  fi

  ffmpeg -v error -y \
    -i "$raw_path" \
    -i "$alpha_path" \
    -filter_complex "[0:v]format=rgba[base];[1:v]format=gray[mask];[base][mask]alphamerge" \
    -frames:v 1 -update 1 \
    "$out_path"

  ((count_ok+=1))
done < <(find "${find_args[@]}" -print0)

echo "Done. processed=$count_total merged=$count_ok skipped=$count_skipped"
