"""Generate original PCM audio and RIFF INFO tags for the Windows smoke run."""
import argparse
import array
import math
import struct
import zlib
from pathlib import Path


def chunk(name, data):
    return name + struct.pack("<I", len(data)) + data + bytes(len(data) % 2)


def album_cover(palette):
    size = 100
    pixels = bytearray()
    for y in range(size):
        pixels.append(0)
        for x in range(size):
            diagonal = (x + 2 * y) % 46
            ring = (x - 57) ** 2 + (y - 43) ** 2
            color = palette[0] if diagonal < 12 else palette[1] if ring < 1000 else palette[2]
            pixels.extend(color)

    def block(name, contents):
        return struct.pack(">I", len(contents)) + name + contents + struct.pack(">I", zlib.crc32(name + contents))

    return (b"\x89PNG\r\n\x1a\n" + block(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 2, 0, 0, 0))
        + block(b"IDAT", zlib.compress(pixels)) + block(b"IEND", b""))


def id3_tag(title, artist, album):
    frames = b""
    for label, value in [(b"TIT2", title), (b"TPE1", artist), (b"TALB", album)]:
        text = b"\0" + value.encode("ascii")
        frames += label + struct.pack(">I", len(text)) + b"\0\0" + text
    palette = ((131, 227, 242), (53, 89, 113), (18, 30, 43)) if album == "Night Signals" else ((245, 139, 131), (86, 51, 142), (27, 21, 51))
    picture = b"\0image/png\0\x03\0" + album_cover(palette)
    frames += b"APIC" + struct.pack(">I", len(picture)) + b"\0\0" + picture
    size = bytes((len(frames) >> shift) & 127 for shift in (21, 14, 7, 0))
    return b"ID3\x03\0\0" + size + frames


def generate(out, title, artist, album, notes):
    rate = 22050
    length = 30
    pcm = array.array("h")
    for frame in range(rate * length):
        time = frame / rate
        beat = int(time * 2)
        pulse = math.exp(-4 * (time * 2 - beat))
        note = notes[(beat // 2) % len(notes)]
        signal = (math.sin(math.tau * note * time) + .28 * math.sin(math.tau * note * 2 * time)) * .2 * pulse
        signal += .06 * math.sin(math.tau * notes[0] / 2 * time) * (1 + math.sin(math.tau * time / 3))
        fade = min(1, time * 8, (length - time) * 2)
        pcm.append(round(32767 * signal * fade))
    tags = b"INFO" + b"".join(chunk(key, value.encode("ascii") + b"\0")
        for key, value in [(b"INAM", title), (b"IART", artist), (b"IPRD", album)])
    payload = (b"WAVE" + chunk(b"fmt ", struct.pack("<HHIIHH", 1, 1, rate, rate * 2, 2, 16))
        + chunk(b"LIST", tags) + chunk(b"data", pcm.tobytes()) + chunk(b"ID3 ", id3_tag(title, artist, album)))
    out.write_bytes(chunk(b"RIFF", payload))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    folder = parser.parse_args().folder
    folder.mkdir(parents=True, exist_ok=True)
    for title, artist, album, notes in [
        ("Low Orbit", "Signal Room", "Night Signals", (110, 130.81, 146.83, 164.81)),
        ("Prism Lines", "Signal Room", "Night Signals", (130.81, 164.81, 196, 220)),
        ("Quiet Frequency", "North Relay", "Blue Hour", (146.83, 174.61, 220, 261.63)),
    ]:
        generate(folder / (title + ".wav"), title, artist, album, notes)


if __name__ == "__main__":
    main()
