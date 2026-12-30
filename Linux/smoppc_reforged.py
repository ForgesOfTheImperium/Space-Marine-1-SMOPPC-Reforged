#!/usr/bin/env python3
"""Independent, standard-library SMOPPC Reforged for Linux (Python 3.9+).
Credits: Santos and Cope for original SMOPPC and foundational format research.
"""
import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import queue
import shutil
import struct
import sys
import tempfile
import threading
import time
import urllib.request
import uuid
import zipfile
import zlib

VERSION = '1.1.0'
REPOSITORY = 'ForgesOfTheImperium/Space-Marine-1-SMOPPC-Reforged'
TITLE = 'Space Marine 1 - SMOPPC Reforged - Anniversary & Master Crafted Edition'
TYPES = {
    '4c76c1757cdc38a2': 'attr_pc', 'e04a4fb7dc14d678': 'bmat',
    'cb9a6c17fc68826f': 'dcm', '7383a34db2b0f14f': 'dds',
    '4e2f41194b1ac8f0': 'flowdistance', 'e9445f12a6de7211': 'gfx',
    'de09e46deb62c29d': 'hkt', '655e446364ab3df3': 'hkxx',
    'ae5da7d59cb60ff7': 'Layer', '550d5b421fd43b35': 'lua',
    '7ab41f676f7d0359': 'nav', 'c4bd7fe5408c244d': 'O3d',
    '16bfc245e97d570d': 'object-manifest', 'd982644e0181f0a6': 'ppk',
    'dfd357267ab59a57': 'PSystem', '4f7693b73ae22cb5': 'region',
    'a386d0db4b26d311': 'ssdecal', '6e37a057b6cf15de': 'tpage',
    '04d521e716e65d39': 'tfnt', '3c4667de3d8a5c99': 'wmem',
    '3128818b8c45e3e5': 'world',
}
UPDATE_FILES = {'smoppc_reforged.py', 'launch.sh', 'README.md', 'CREDITS.md', 'LICENSE'}


def need(ok, message):
    if not ok:
        raise ValueError(message)


def read(stream, size):
    data = stream.read(size)
    need(len(data) == size, 'Truncated archive/database')
    return data


def number(stream, fmt='<I'):
    return struct.unpack(fmt, read(stream, 4))[0]


def count(stream):
    value = number(stream)
    need(value <= 1_000_000, 'Unreasonable index count')
    return value


def string(stream, endian='<'):
    length = number(stream, endian + 'I')
    need(length <= 1_048_576, 'Unreasonable string length')
    return read(stream, length).decode('utf-8').rstrip('\0')


class Archive:
    def __init__(self, filename):
        self.path = Path(filename).absolute()
        self.entries, self.links = [], []
        with self.path.open('rb') as source:
            need(read(source, 5) == b'OBPK\0' and number(source) == 10 and number(source) == 0, 'Expected OBPK version 10')
            total = count(source)
            number(source)
            start, length, self.raw_size = number(source), number(source), number(source)
            end = start + length
            need(start >= 49 and end + 4 <= self.path.stat().st_size, 'Invalid index bounds')
            source.seek(start)
            self.links = [[number(source, '<i') for _ in range(count(source))] for _ in range(count(source))]
            for _ in range(count(source)):
                string(source)
            types = [(read(source, 8).hex(), count(source)) for _ in range(count(source))]
            need(sum(n for _, n in types) == total, 'Resource count mismatch')
            offset = 0
            for kind, n in types:
                for _ in range(n):
                    name, directory = string(source), string(source)
                    size, link, stored = number(source), number(source, '<i'), number(source)
                    number(source)
                    number(source)
                    read(source, read(source, 1)[0])
                    need(stored == size, 'Unsupported individually compressed resource')
                    need(link == -1 or 0 <= link < len(self.links), 'Invalid package link')
                    self.entries.append(dict(name=name, directory=directory, kind=kind, size=size, link=link, offset=offset, index=len(self.entries)))
                    offset += size
            need(source.tell() <= end and offset == self.raw_size, 'Resource size/index mismatch')
            need(not any(read(source, end - source.tell())), 'Unexpected index padding')
            need(number(source) == self.raw_size, 'Stream size mismatch')
            self.data = source.tell()
        self.packages = self._packages()

    def _packages(self):
        config = None
        for folder in list(self.path.parents)[:6]:
            for relative in ('config/packages.xml.bin', 'data/config/packages.xml.bin'):
                candidate = folder / relative
                if candidate.is_file():
                    config = candidate
                    break
            if config:
                break
        result = {}
        if config:
            with config.open('rb') as source:
                n = number(source, '>I')
                need(n <= 1_000_000, 'Unreasonable package count')
                for _ in range(n):
                    number(source, '>I')
                    read(source, 8)
                    name = string(source, '>')
                    read(source, 8)
                    directory = string(source, '>')
                    ident = number(source, '>i')
                    number(source, '>I')
                    result[name.lower()] = result[ident] = (directory, name)
                need(not source.read(1), 'Trailing package database data')
        return result

    def relative(self, entry):
        destinations = []
        if entry['link'] >= 0:
            for ident in self.links[entry['link']]:
                if ident != -1:
                    destinations.append(self.packages.get(ident, ('by-archive/' + self.path.stem, 'unresolved-package-' + str(ident & 0xffffffff))))
        else:
            destinations.append(self.packages.get(self.path.stem.lower(), ('by-archive', self.path.stem)))
        if not destinations:
            destinations = [('by-archive', self.path.stem)]
        extension = TYPES.get(entry['kind'], 'type_' + entry['kind'])
        return list(dict.fromkeys('/'.join(part for part in (directory + '/' + name + '/' + entry['directory'].strip('/\\') + '/' + entry['name'] + '.' + extension).replace('\\', '/').split('/') if part) for directory, name in destinations))


def cancelled(stop):
    if stop and stop.is_set():
        raise InterruptedError('Cancelled')


def inflate(source, length, output, limit, stop):
    decoder, produced = zlib.decompressobj(), 0
    while length:
        cancelled(stop)
        data = read(source, min(length, 65536))
        length -= len(data)
        while data:
            block = decoder.decompress(data, 65536)
            data = decoder.unconsumed_tail
            produced += len(block)
            need(produced <= limit, 'Decompression exceeded expected size')
            output.write(block)
        need(not decoder.unused_data, 'Trailing compressed data')
    need(decoder.eof, 'Truncated zlib stream')
    return produced


def decode(archive, raw, stop=None):
    with archive.path.open('rb') as source:
        source.seek(archive.data)
        header = source.read(2)
        flat = len(header) == 2 and header[0] & 15 == 8 and int.from_bytes(header, 'big') % 31 == 0
        source.seek(archive.data)
        if flat:
            try:
                size = inflate(source, archive.path.stat().st_size - archive.data, raw, archive.raw_size, stop)
                need(size == archive.raw_size, 'Raw size mismatch')
                raw.seek(0)
                return 'Anniversary / flat zlib'
            except (ValueError, zlib.error):
                raw.seek(0)
                raw.truncate()
        source.seek(archive.data)
        blocks, size = 0, 0
        while source.tell() < archive.path.stat().st_size:
            cancelled(stop)
            length = number(source)
            need(6 <= length <= archive.path.stat().st_size - source.tell(), 'Invalid chunk size')
            produced = inflate(source, length, raw, min(1048576, archive.raw_size - size), stop)
            need(produced > 0, 'Empty compressed chunk')
            size += produced
            blocks += 1
        need(size == archive.raw_size, 'Chunked stream size mismatch')
        raw.seek(0)
        return 'Master Crafted / %d zlib chunks' % blocks


def safe(root, relative):
    root = Path(root).absolute()
    parts = relative.replace('\\', '/').split('/')
    need(parts and not relative.startswith(('/', '\\')) and all(p and p not in ('.', '..') and not any(c in p for c in '\x00:') for p in parts), 'Unsafe archive path')
    target = root.joinpath(*parts)
    need(root in target.parents, 'Archive path escapes output folder')
    for ancestor in [root, *target.parents, target]:
        need(not ancestor.is_symlink(), 'Output contains a symlink')
    return target


def extract(filename, destination, selected=None, overwrite=False, stop=None, log=print):
    archive = Archive(filename)
    chosen = [e for e in archive.entries if selected is None or e['index'] in selected]
    targets = [(e, [safe(destination, path) for path in archive.relative(e)]) for e in chosen]
    for _, paths in targets:
        for target in paths:
            need(archive.path.parent not in target.parents, 'Choose output outside the source package folder')
    written = skipped = 0
    with tempfile.TemporaryFile() as raw:
        log('Reading ' + archive.path.name + '…')
        form = decode(archive, raw, stop)
        for entry, paths in targets:
            for target in paths:
                cancelled(stop)
                if target.exists() and not overwrite:
                    skipped += 1
                    continue
                target.parent.mkdir(parents=True, exist_ok=True)
                temporary = target.parent / ('.smoppc-' + uuid.uuid4().hex + '.tmp')
                try:
                    with temporary.open('xb') as output:
                        raw.seek(entry['offset'])
                        left = entry['size']
                        while left:
                            cancelled(stop)
                            data = read(raw, min(left, 65536))
                            output.write(data)
                            left -= len(data)
                    os.replace(temporary, target)
                    written += 1
                finally:
                    if temporary.exists():
                        temporary.unlink()
    log('%s: %s; written %d, skipped %d' % (archive.path.name, form, written, skipped))
    return dict(archive=str(archive.path), format=form, resources=len(chosen), written=written, skippedExisting=skipped, mappedPaths=bool(archive.packages))


def request(url):
    req = urllib.request.Request(url, headers={'User-Agent': 'SMOPPC-Reforged/' + VERSION, 'Accept': 'application/vnd.github+json'})
    with urllib.request.urlopen(req, timeout=60) as response:
        return response.read(100 * 1024 * 1024)


def version(text):
    text = text.lstrip('vV')
    need(all(p.isdigit() for p in text.split('.')), 'Unsupported release version')
    return tuple(int(p) for p in text.split('.'))


def stage_update(data, digest):
    need(digest == 'sha256:' + hashlib.sha256(data).hexdigest(), 'Update SHA-256 verification failed')
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        need(len(archive.namelist()) == len(UPDATE_FILES) and set(archive.namelist()) == UPDATE_FILES, 'Unexpected update ZIP contents')
        need(all(e.file_size <= 50 * 1024 * 1024 for e in archive.infolist()), 'Update file too large')
        return {name: archive.read(name) for name in UPDATE_FILES}


def install_update(files, root):
    root = Path(root)
    need(set(files) == UPDATE_FILES, 'Incomplete update')
    need(os.access(root, os.W_OK), 'Install folder is not writable')
    for name in files:
        target = root / name
        need(not target.is_symlink() and not target.is_dir(), 'Unsafe install target')
        need(not target.exists() or os.access(target, os.W_OK), 'Installed file is not writable')
    for name, data in files.items():
        temporary = root / ('.smoppc-update-' + uuid.uuid4().hex)
        try:
            temporary.write_bytes(data)
            temporary.chmod(0o755 if name == 'launch.sh' else 0o644)
            os.replace(temporary, root / name)
        finally:
            if temporary.exists():
                temporary.unlink()


class Window:
    def __init__(self):
        import tkinter as tk
        from tkinter import ttk, filedialog, messagebox
        self.tk, self.ttk, self.dialog, self.message = tk, ttk, filedialog, messagebox
        self.root = tk.Tk()
        self.root.title(TITLE)
        self.root.geometry('1180x780')
        self.root.minsize(900, 600)
        self.events, self.stop = queue.Queue(), threading.Event()
        self.busy = False
        self.paths, self.checked, self.resource_checked = [], set(), set()
        self.inspected = None
        self.source, self.output = tk.StringVar(), tk.StringVar()
        for label, variable, command in [('Archives folder', self.source, self.browse), ('Output folder', self.output, self.browse_output)]:
            row = ttk.Frame(self.root, padding=6)
            row.pack(fill='x')
            ttk.Label(row, text=label, width=16).pack(side='left')
            ttk.Entry(row, textvariable=variable).pack(side='left', fill='x', expand=True)
            ttk.Button(row, text='Browse…', command=command).pack(side='left')
        bar = ttk.Frame(self.root, padding=6)
        bar.pack(fill='x')
        for label, action in [('Add archives…', self.add), ('Select all', lambda: self.check_all(True)), ('Select none', lambda: self.check_all(False)), ('Check for updates', self.update), ('About / Credits', self.about)]:
            ttk.Button(bar, text=label, command=action).pack(side='left', padx=3)
        pane = ttk.Panedwindow(self.root, orient='horizontal')
        pane.pack(fill='both', expand=True, padx=8)
        self.archives = self.tree(pane, 'Archive')
        self.resources = self.tree(pane, 'Resource / output path')
        self.archives.bind('<<TreeviewSelect>>', self.inspect)
        self.archives.bind('<Button-1>', lambda e: self.toggle(e, False))
        self.resources.bind('<Button-1>', lambda e: self.toggle(e, True))
        self.archives.bind('<space>', lambda e: self.toggle_key(False))
        self.resources.bind('<space>', lambda e: self.toggle_key(True))
        options = ttk.Frame(self.root, padding=6)
        options.pack(fill='x')
        self.individual, self.overwrite = tk.BooleanVar(), tk.BooleanVar()
        ttk.Checkbutton(options, text='Extract selected files from inspected archive only', variable=self.individual).pack(side='left')
        ttk.Button(options, text='All files', command=lambda: self.check_resources(True)).pack(side='left')
        ttk.Button(options, text='No files', command=lambda: self.check_resources(False)).pack(side='left')
        ttk.Checkbutton(options, text='Overwrite existing files', variable=self.overwrite).pack(side='left')
        self.log = tk.Text(self.root, height=8, state='disabled')
        self.log.pack(fill='x', padx=8)
        bottom = ttk.Frame(self.root, padding=8)
        bottom.pack(fill='x')
        self.progress = ttk.Progressbar(bottom)
        self.progress.pack(side='left', fill='x', expand=True)
        ttk.Button(bottom, text='Extract', command=self.start).pack(side='left', padx=8)
        ttk.Button(bottom, text='Cancel', command=self.stop.set).pack(side='left')
        self.root.protocol('WM_DELETE_WINDOW', self.close)
        self.root.after(50, self.poll)

    def tree(self, pane, title):
        frame = self.ttk.Frame(pane)
        tree = self.ttk.Treeview(frame, columns=('check', 'name'), show='headings', selectmode='browse')
        tree.heading('check', text='✓')
        tree.heading('name', text=title)
        tree.column('check', width=36, minwidth=36, stretch=False)
        tree.column('name', width=430)
        scroll = self.ttk.Scrollbar(frame, orient='vertical', command=tree.yview)
        tree.configure(yscrollcommand=scroll.set)
        tree.pack(side='left', fill='both', expand=True)
        scroll.pack(side='right', fill='y')
        pane.add(frame, weight=1)
        return tree

    def write(self, text):
        self.log.configure(state='normal')
        self.log.insert('end', str(text) + '\n')
        self.log.see('end')
        self.log.configure(state='disabled')

    def browse(self):
        if self.busy:
            return
        folder = self.dialog.askdirectory()
        if folder:
            root = Path(folder)
            root = root / 'data' if (root / 'data/packages').is_dir() else root
            self.source.set(str(root))
            self.paths = sorted(root.rglob('*.oppc'))
            self.checked = set(range(len(self.paths)))
            self.refresh()

    def browse_output(self):
        if not self.busy:
            folder = self.dialog.askdirectory()
            if folder:
                self.output.set(folder)

    def add(self):
        if self.busy:
            return
        for filename in self.dialog.askopenfilenames(filetypes=[('OPPC archives', '*.oppc')]):
            path = Path(filename)
            if path not in self.paths:
                self.checked.add(len(self.paths))
                self.paths.append(path)
        self.refresh()

    def refresh(self):
        self.archives.delete(*self.archives.get_children())
        for n, path in enumerate(self.paths):
            self.archives.insert('', 'end', iid=str(n), values=('☑' if n in self.checked else '☐', path.name))

    def toggle(self, event, resource):
        if self.busy:
            return 'break'
        tree = self.resources if resource else self.archives
        row = tree.identify_row(event.y)
        if row and tree.identify_column(event.x) == '#1':
            self.set_check(tree, int(row), self.resource_checked if resource else self.checked)
            tree.selection_set(row)
            return 'break'

    def toggle_key(self, resource):
        tree = self.resources if resource else self.archives
        if not self.busy and tree.selection():
            self.set_check(tree, int(tree.selection()[0]), self.resource_checked if resource else self.checked)
        return 'break'

    @staticmethod
    def set_check(tree, ident, checked):
        checked.symmetric_difference_update({ident})
        tree.set(str(ident), 'check', '☑' if ident in checked else '☐')

    def check_all(self, enabled):
        if not self.busy:
            self.individual.set(False)
            self.checked = set(range(len(self.paths))) if enabled else set()
            self.refresh()

    def check_resources(self, enabled):
        if not self.busy:
            self.individual.set(True)
            self.resource_checked = {int(i) for i in self.resources.get_children()} if enabled else set()
            for ident in self.resources.get_children():
                self.resources.set(ident, 'check', '☑' if int(ident) in self.resource_checked else '☐')

    def inspect(self, _=None):
        if self.busy or not self.archives.selection():
            return
        try:
            self.inspected = self.paths[int(self.archives.selection()[0])]
            archive = Archive(self.inspected)
            self.resources.delete(*self.resources.get_children())
            self.resource_checked = set(range(len(archive.entries)))
            for entry in archive.entries:
                self.resources.insert('', 'end', iid=str(entry['index']), values=('☑', ' | '.join(archive.relative(entry))))
        except Exception as error:
            self.write('Inspect error: ' + str(error))

    def start(self):
        if self.busy:
            return
        files = [self.inspected] if self.individual.get() and self.inspected else [self.paths[n] for n in sorted(self.checked)]
        selected = set(self.resource_checked) if self.individual.get() else None
        if not self.output.get() or not files or selected == set():
            self.message.showerror(TITLE, 'Choose an output folder and archives/files to extract.')
            return
        output, overwrite = Path(self.output.get()), self.overwrite.get()
        self.busy = True
        self.stop.clear()
        self.progress.configure(maximum=len(files), value=0)
        def work():
            reports, errors, stopped = [], 0, False
            try:
                for n, filename in enumerate(files):
                    try:
                        reports.append(extract(filename, output, selected, overwrite, self.stop, lambda s: self.events.put(('log', s))))
                    except InterruptedError:
                        stopped = True
                        break
                    except Exception as error:
                        errors += 1
                        self.events.put(('log', 'ERROR: ' + str(error)))
                    self.events.put(('progress', n + 1))
                output.mkdir(parents=True, exist_ok=True)
                report = output / ('smoppc-report-' + uuid.uuid4().hex + '.json')
                report.write_text(json.dumps(dict(cancelled=stopped, errors=errors, archives=reports), indent=2))
                self.events.put(('log', ('Cancelled' if stopped else 'Finished') + ': %d errors. %s' % (errors, report)))
            except Exception as error:
                self.events.put(('log', 'ERROR: ' + str(error)))
            finally:
                self.events.put(('done', None))
        threading.Thread(target=work, daemon=True).start()

    def poll(self):
        while not self.events.empty():
            kind, data = self.events.get()
            if kind == 'log':
                self.write(data)
            elif kind == 'progress':
                self.progress.configure(value=data)
            elif kind == 'done':
                self.busy = False
            elif kind == 'release':
                self.offer_update(data)
        self.root.after(50, self.poll)

    def update(self):
        if self.busy:
            return
        self.busy = True
        self.write('Checking for updates…')
        def work():
            try:
                release = json.loads(request('https://api.github.com/repos/' + REPOSITORY + '/releases/latest'))
                need(not release['draft'] and not release['prerelease'], 'No stable release available')
                if version(release['tag_name']) <= version(VERSION):
                    self.events.put(('log', 'You are up to date (' + VERSION + ').'))
                    return
                asset = next(a for a in release['assets'] if a['name'].startswith('Space-Marine-1-SMOPPC-Reforged-') and a['name'].endswith('-linux.zip'))
                url = asset['browser_download_url']
                need(url.startswith('https://github.com/' + REPOSITORY + '/releases/download/'), 'Unexpected download URL')
                files = stage_update(request(url), asset.get('digest'))
                self.events.put(('release', (release['tag_name'], files)))
            except Exception as error:
                self.events.put(('log', 'Update failed: ' + str(error)))
            finally:
                self.events.put(('done', None))
        threading.Thread(target=work, daemon=True).start()

    def offer_update(self, release):
        tag, files = release
        if self.message.askyesno('Update ready', 'Verified ' + tag + '. Install and restart? No old-version backup will be retained.'):
            try:
                install_update(files, Path(__file__).resolve().parent)
                os.execv(sys.executable, [sys.executable, str(Path(__file__).resolve())])
            except Exception as error:
                self.message.showerror('Update failed', str(error) + '\nRetry or download a fresh GitHub release.')

    def about(self):
        self.message.showinfo('Credits', TITLE + '\n' + VERSION + '\n\nCredits to Santos and Cope for original SMOPPC and pioneering tools/format research.\nIndependent implementation: ForgesOfTheImperium.')

    def close(self):
        if self.busy:
            self.stop.set()
            self.write('Cancelling; close again after the operation finishes.')
        else:
            self.root.destroy()


def main():
    parser = argparse.ArgumentParser(description=TITLE)
    parser.add_argument('--version', action='version', version=VERSION)
    parser.add_argument('--extract', nargs=2, metavar=('ARCHIVE', 'OUTPUT'))
    parser.add_argument('--indices', help='Comma-separated resource indices')
    parser.add_argument('--overwrite', action='store_true')
    parser.add_argument('--verify', nargs='+', metavar='ARCHIVE')
    parser.add_argument('--scan', metavar='FOLDER')
    args = parser.parse_args()
    if args.extract:
        selected = {int(i) for i in args.indices.split(',')} if args.indices else None
        print(json.dumps(extract(*args.extract, selected=selected, overwrite=args.overwrite)))
    elif args.verify:
        for filename in args.verify:
            with tempfile.TemporaryFile() as raw:
                archive = Archive(filename)
                print(str(filename) + ': ' + decode(archive, raw))
    elif args.scan:
        n = 0
        for filename in Path(args.scan).rglob('*.oppc'):
            archive = Archive(filename)
            for entry in archive.entries:
                for relative in archive.relative(entry):
                    safe(Path(tempfile.gettempdir()) / 'smoppc-path-check', relative)
            n += 1
        print('Validated indices/output paths for %d archives.' % n)
    else:
        Window().root.mainloop()


if __name__ == '__main__':
    try:
        main()
    except Exception as error:
        print('ERROR:', error, file=sys.stderr)
        sys.exit(1)
