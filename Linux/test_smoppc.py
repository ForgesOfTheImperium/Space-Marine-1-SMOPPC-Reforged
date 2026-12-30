import hashlib
import io
import json
import os
from pathlib import Path
import struct
import sys
import tempfile
import threading
import time
import unittest
import zipfile
import zlib
import smoppc_reforged as app


def text(value, endian='<'):
    data = value.encode()
    return struct.pack(endian + 'I', len(data)) + data


def fixture(root, chunked=False, linked=False):
    folder = Path(root) / 'game/data/packages'
    folder.mkdir(parents=True, exist_ok=True)
    raw = (b'original resource data\0' * 110000) + b'end'
    split = 110
    entries = [raw[:split], raw[split:]]
    index = struct.pack('<I', 1 if linked else 0)
    if linked:
        index += struct.pack('<Iii', 2, 7, -1)
    index += struct.pack('<II', 0, 1)
    index += bytes.fromhex('e04a4fb7dc14d678') + struct.pack('<I', 2)
    for n, data in enumerate(entries):
        index += text('resource%d' % n) + text('models') + struct.pack('<IiIII', len(data), 0 if linked else -1, len(data), 0, 0) + b'\0'
    header = struct.pack('<4sBIIIIIII', b'OBPK', 0, 10, 0, 2, 0, 49, len(index), len(raw)) + bytes(16)
    if chunked:
        compressed = b''
        for offset in range(0, len(raw), 1048576):
            block = zlib.compress(raw[offset:offset+1048576])
            compressed += struct.pack('<I', len(block)) + block
    else:
        compressed = zlib.compress(raw)
    path = folder / ('chunked.oppc' if chunked else 'flat.oppc')
    path.write_bytes(header + index + struct.pack('<I', len(raw)) + compressed)
    config = folder.parent / 'config'
    config.mkdir(exist_ok=True)
    database = struct.pack('>II', 1, 0) + bytes(8) + text(path.stem, '>') + bytes(8) + text('art', '>') + struct.pack('>II', 7, 0)
    (config / 'packages.xml.bin').write_bytes(database)
    return path, entries


class ExtractionTests(unittest.TestCase):
    def test_editions_and_links(self):
        for chunked in (False, True):
            with tempfile.TemporaryDirectory() as root:
                path, entries = fixture(root, chunked, linked=True)
                output = Path(root) / 'output'
                report = app.extract(path, output, log=lambda _: None)
                self.assertEqual(report['written'], 2)
                for n, data in enumerate(entries):
                    self.assertEqual((output / ('art/' + path.stem + '/models/resource%d.bmat' % n)).read_bytes(), data)
                self.assertEqual(app.extract(path, output, log=lambda _: None)['skippedExisting'], 2)
                selected = app.extract(path, Path(root) / 'selected', selected={1}, log=lambda _: None)
                self.assertEqual(selected['written'], 1)

    def test_safety_checksum_cancel(self):
        with tempfile.TemporaryDirectory() as root:
            for relative in ('../evil', 'x/../evil', '/evil', 'x/evil:stream'):
                with self.assertRaises(ValueError):
                    app.safe(root, relative)
            if os.name != 'nt':
                (Path(root) / 'link').symlink_to('/tmp', target_is_directory=True)
                with self.assertRaises(ValueError):
                    app.safe(root, 'link/evil')
            path, _ = fixture(root)
            stop = threading.Event()
            stop.set()
            with self.assertRaises(InterruptedError):
                app.extract(path, Path(root) / 'cancel', stop=stop, log=lambda _: None)
            self.assertFalse((Path(root) / 'cancel').exists())
            data = bytearray(path.read_bytes())
            data[-1] ^= 1
            path.write_bytes(data)
            with self.assertRaises((ValueError, zlib.error)):
                with tempfile.TemporaryFile() as raw:
                    app.decode(app.Archive(path), raw)

    def test_update(self):
        self.assertGreater(app.version('v1.2.0'), app.version('1.1.0'))
        stream = io.BytesIO()
        with zipfile.ZipFile(stream, 'w') as zip_file:
            for name in app.UPDATE_FILES:
                zip_file.writestr(name, 'new ' + name)
        data = stream.getvalue()
        staged = app.stage_update(data, 'sha256:' + hashlib.sha256(data).hexdigest())
        with self.assertRaises(ValueError):
            app.stage_update(data, 'sha256:bad')
        with tempfile.TemporaryDirectory() as root:
            for name in app.UPDATE_FILES:
                (Path(root) / name).write_text('old')
            app.install_update(staged, root)
            self.assertEqual(set(p.name for p in Path(root).iterdir()), app.UPDATE_FILES)
            for name in app.UPDATE_FILES:
                self.assertEqual((Path(root) / name).read_text(), 'new ' + name)
        stream = io.BytesIO()
        with zipfile.ZipFile(stream, 'w') as zip_file:
            zip_file.writestr('../evil', 'x')
        with self.assertRaises(ValueError):
            data = stream.getvalue()
            app.stage_update(data, 'sha256:' + hashlib.sha256(data).hexdigest())


class GuiTests(unittest.TestCase):
    @unittest.skipUnless('--gui' in sys.argv, 'GUI test requires display / xvfb')
    def test_gui(self):
        with tempfile.TemporaryDirectory() as root:
            path, _ = fixture(root, True)
            window = app.Window()
            try:
                window.paths = [path]
                window.checked = {0}
                window.refresh()
                window.root.update()
                x, y, _, h = window.archives.bbox('0', 'name')
                window.archives.event_generate('<Button-1>', x=x+50, y=y+h//2)
                window.archives.event_generate('<ButtonRelease-1>', x=x+50, y=y+h//2)
                window.root.update()
                self.assertEqual(window.checked, {0})
                self.assertEqual(len(window.resources.get_children()), 2)
                window.archives.event_generate('<Button-1>', x=8, y=y+h//2)
                window.root.update()
                self.assertFalse(window.checked)
                window.archives.event_generate('<Button-1>', x=8, y=y+h//2)
                window.root.update()
                self.assertEqual(window.checked, {0})
                window.output.set(str(Path(root) / 'output'))
                window.start()
                deadline = time.monotonic() + 30
                while window.busy and time.monotonic() < deadline:
                    window.root.update()
                    time.sleep(.02)
                self.assertFalse(window.busy)
                report = next((Path(root) / 'output').glob('smoppc-report-*.json'))
                self.assertEqual(json.loads(report.read_text())['errors'], 0)
            finally:
                window.root.destroy()


if __name__ == '__main__':
    if '--gui' in sys.argv:
        sys.argv.remove('--gui')
        # unittest skip predicate was evaluated at class definition above.
    unittest.main()
