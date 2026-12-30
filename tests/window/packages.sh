#!/usr/bin/env bash
# Installs what a window test needs on GitHub's computer: a virtual screen, a window manager, a mouse
# and the tools for pictures and films. Now and then the package server stands still for twenty minutes
# without an error, so each try has a time limit and what is already here is kept for the next one.
# Only the download has a limit: an installation that is cut off in the middle leaves a broken computer.
set -euo pipefail

packages=(xvfb openbox xdotool imagemagick ffmpeg x11-utils libice6 libsm6 libfontconfig1)
apt=(apt-get -qq -o Acquire::Retries=2 -o Acquire::http::Timeout=20 -o Acquire::https::Timeout=20)

fetch() {
  sudo timeout -k 10 90 "${apt[@]}" update &&
    sudo timeout -k 10 150 "${apt[@]}" install -y --download-only "${packages[@]}"
}

for try in 1 2 3 4; do
  if fetch; then
    sudo "${apt[@]}" install -y "${packages[@]}"
    exit 0
  fi
  echo "::notice::The package server didn't answer in time (try $try of 4)."
  sleep 5
done

echo "::error::The package server didn't answer in four tries. Nothing of Harmonia was tested here."
exit 1
