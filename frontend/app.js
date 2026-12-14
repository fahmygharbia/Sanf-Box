const form = document.getElementById('pack-form');
const state = document.getElementById('state');
const go = document.getElementById('go');
const result = document.getElementById('result');
const theme = document.getElementById('theme');

const setState = (message, isError) => {
  state.textContent = message;
  state.classList.toggle('error', Boolean(isError));
};

// The pack is Arabic, so Arabic comes first; the toggle is remembered.
const stored = localStorage.getItem('sanfbox-theme');
document.documentElement.dataset.theme = stored === 'light' ? 'light' : 'dark';
theme.textContent = document.documentElement.dataset.theme === 'dark' ? 'الوضع الفاتح' : 'الوضع الغامق';

theme.addEventListener('click', () => {
  const next = document.documentElement.dataset.theme === 'dark' ? 'light' : 'dark';
  document.documentElement.dataset.theme = next;
  localStorage.setItem('sanfbox-theme', next);
  theme.textContent = next === 'dark' ? 'الوضع الفاتح' : 'الوضع الغامق';
});

const cell = (text, className) => {
  const td = document.createElement('td');
  td.textContent = text ?? '—';
  if (className) td.className = className;
  return td;
};

const linkCell = (url) => {
  const td = document.createElement('td');
  const a = document.createElement('a');
  a.href = url;
  a.textContent = url;
  a.target = '_blank';
  a.rel = 'noreferrer';
  td.appendChild(a);
  return td;
};

const show = (summary) => {
  document.getElementById('supplier').textContent = summary.supplier?.title ?? '—';
  const stats = summary.stats ?? {};
  document.getElementById('meta').textContent =
    `${stats.products ?? 0} منتج · ${stats.postsRead ?? 0} بوست اتقرأ · ${stats.duplicatesCollapsed ?? 0} بوست اتلم كتكرار`;

  const docx = document.getElementById('docx');
  const pdf = document.getElementById('pdf');
  docx.href = summary.docx;
  pdf.href = summary.pdf;
  docx.setAttribute('download', 'pack.docx');
  pdf.setAttribute('download', 'pack.pdf');

  const body = document.querySelector('#products tbody');
  body.replaceChildren();
  for (const product of summary.products ?? []) {
    const row = document.createElement('tr');
    row.appendChild(cell(product.position));
    row.appendChild(cell(product.name ?? '—'));
    row.appendChild(cell(product.sku));
    row.appendChild(cell(product.unitPrice));
    row.appendChild(cell(product.cartonPrice));
    row.appendChild(cell(product.unitsPerCarton));
    row.appendChild(cell(product.status));
    row.appendChild(linkCell(product.link));
    body.appendChild(row);
  }

  result.classList.remove('hidden');
};

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  const channel = document.getElementById('channel').value.trim().replace(/^@/, '');
  const days = Number(document.getElementById('days').value) || 20;
  const readPictures = document.getElementById('pictures').checked;

  if (!channel) {
    setState('اكتب اسم القناة الأول.', true);
    return;
  }

  go.disabled = true;
  result.classList.add('hidden');
  setState('بنجهز الباك… القناة اللي فيها بوستات كتير بتاخد دقيقة أو أكتر.');

  try {
    const response = await fetch('/api/packs', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ channel, days, readPictures }),
    });

    const payload = await response.json().catch(() => ({}));
    if (!response.ok) {
      setState(payload.error ?? 'حصلت مشكلة في بناء الباك.', true);
      return;
    }

    show(payload);
    setState('خلص. الملفين جاهزين تحت.');
  } catch (error) {
    setState('مش قادر أوصل للسيرفر. اتأكد إن الـ API شغال.', true);
  } finally {
    go.disabled = false;
  }
});
