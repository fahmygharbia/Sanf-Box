import subprocess, time, os, zipfile, re, sys
import xml.etree.ElementTree as ET

W = '{http://schemas.openxmlformats.org/wordprocessingml/2006/main}'
ENV = dict(os.environ)


def run(channel, days, out):
    t0 = time.time()
    p = subprocess.Popen(
        ['dotnet', 'run', '--project', 'src/SanfBox.Cli', '--no-build', '--',
         '--channel', channel, '--out', out, '--days', str(days)],
        stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, env=ENV)
    last = ''
    for line in p.stdout:
        if line.startswith('[') or line.startswith('supplier'):
            last = line.rstrip()
            print(f"  {time.time()-t0:6.1f}s {last[:130]}", flush=True)
        if time.time() - t0 > 105:
            p.kill()
            print('  KILLED at 105s')
            break
    p.wait()
    return time.time() - t0


def stats(out):
    docx = os.path.join(out, 'pack.docx')
    if not os.path.exists(docx):
        return None
    z = zipfile.ZipFile(docx)
    root = ET.fromstring(z.read('word/document.xml'))
    rows = []
    for t in root.iter(W + 'tbl'):
        for tr in t.iter(W + 'tr'):
            rows.append(' '.join(''.join(x.text or '' for x in tc.iter(W + 't')) for tc in tr.findall(W + 'tc')))
    named = coded = priced = 0
    products = 0
    sample = []
    for i, row in enumerate(rows):
        if re.match(r'^\d+\s', row) and ('نص' in row or 'صورة فقط' in row or 'مراجعة' in row):
            products += 1
            name = row.split('  ')[1].strip() if '  ' in row else ''
            has_name = not row.split()[1:2] == ['—']
            if has_name:
                named += 1
            if len(sample) < 4:
                sample.append(row.strip()[:90])
            nxt = rows[i + 1] if i + 1 < len(rows) else ''
            if 'سعر الوحدة' in nxt and 'سعر الوحدة —' not in nxt:
                priced += 1
    return dict(products=products, named=named, priced=priced, sample=sample,
                docx=os.path.getsize(docx), pdf=os.path.getsize(os.path.join(out, 'pack.pdf')))


for channel, days in [('marketsyriamall', 30), ('kidsworldstore', 30)]:
    out = f'/tmp/e2e_{channel}'
    print(f'===== {channel}  days={days}')
    took = run(channel, days, out)
    print(f'  total {took:.1f}s')
    s = stats(out)
    print('  ', s)
