# PA-Jukebox Converter v1.0

A Windows x64 soundtrack conversion tool for Pokémon Mystery Dungeon: Adventure Squad. No game, ROM, extracted soundtrack or cover art is bundled. Use your own local materials.

## Usage

1. Select an edition, its WAD or local audio files, and an output folder. Two Storm WADs have been tested; extraction from original Flame and Light ROMs has not been tested.
2. Select BGM, Japanese script (kana or kanji), track names, artist, album, composer, genre and output format. The default genre is Soundtrack, and the year tag is 2009. Optional cover images are supported except for WAV.
3. Start conversion. Supported formats are FLAC, ALAC (M4A), WAV and MP3.

Preview tracks, edit titles, and save or load the title table. I created the title table; not every name is an official title. Japanese titles are shown when translations are unavailable.

ROM extraction preserves native 32 kHz, 16-bit stereo. Loop count 1 is a loop unit; 2/3 are consecutive native passes. Some tracks require two actual passes for a single loop unit. Loop positions are embedded in FLAC and recorded in result JSON for other formats. Only excess digital silence at the end of non-looping BGM is shortened, retaining 0.25 seconds of the existing zero-valued stereo frames; no audible sample is altered. MP3 is lossy.

## Requirements

- Windows 10/11 64-bit, .NET Framework 4.x
- Microsoft Visual C++ v14 x64 Redistributable (install from Microsoft if needed)
- Free space is checked before conversion (about 2.5 GiB for 30 Storm BGM tracks in ALAC with six workers).
- [Visual C++ Redistributable](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist)

## Licenses

My own application contributions are GPL-3.0-or-later. Third-party components retain their respective licenses; see LICENSE_SCOPE.md and licenses/. The corresponding source distribution includes source code and rebuild instructions.
