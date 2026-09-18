# NVorbis

KC063 uses NVorbis 0.10.5 to decode Ogg Vorbis files into background-owned PCM blocks.

- Package: `NVorbis` 0.10.5
- Source: <https://github.com/NVorbis/NVorbis>
- License: MIT; the complete license text is in [LICENSE.txt](LICENSE.txt).
- Included binary: `NVorbis.dll` from the package's `netstandard2.0` build.

The library is used only by `OggPcmChunkDecoder`; Unity audio callbacks never invoke it.
