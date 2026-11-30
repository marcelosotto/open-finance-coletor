#!/usr/bin/env node
// Gera um SVG de cada bloco Mermaid dos Markdown do repositório e põe, logo abaixo do bloco,
// um link para abrir o diagrama em tela cheia, com zoom.
// O bloco Mermaid continua sendo a fonte: edite o bloco e rode de novo.
//
// Uso (na raiz do repositório):  node scripts/gerar-diagramas.mjs
// Requer o mermaid-cli:           npm i -g @mermaid-js/mermaid-cli
import { readFileSync, writeFileSync, readdirSync, statSync, mkdirSync, rmSync, existsSync } from 'node:fs';
import { join, relative, dirname, sep, posix } from 'node:path';
import { spawnSync } from 'node:child_process';
import { tmpdir } from 'node:os';

const RAIZ = process.cwd();
const SAIDA = join(RAIZ, 'docs', 'diagramas');
const IGNORAR = new Set(['.git', 'node_modules', 'bin', 'obj', '.specify', '.claude', 'diagramas']);
const MARCA = /^<!-- svg: .* -->.*$/;

function markdowns(dir, out = []) {
  for (const nome of readdirSync(dir)) {
    if (IGNORAR.has(nome)) continue;
    const p = join(dir, nome);
    if (statSync(p).isDirectory()) markdowns(p, out);
    else if (nome.endsWith('.md')) out.push(p);
  }
  return out;
}

function nomeDoSvg(arquivo, n) {
  const rel = relative(RAIZ, arquivo).split(sep).join('/').replace(/^docs\//, '').replace(/\.md$/, '');
  return `${rel.replace(/\//g, '--')}--${n}.svg`;
}

function renderizar(fonte, destino) {
  const tmp = join(tmpdir(), `diagrama-${process.pid}.mmd`);
  writeFileSync(tmp, fonte);
  const r = spawnSync(`mmdc -i "${tmp}" -o "${destino}" -b white -q`, { shell: true, encoding: 'utf8' });
  rmSync(tmp, { force: true });
  if (r.status !== 0 || !existsSync(destino)) {
    const msg = (r.stderr || r.stdout || '').split('\n');
    const i = msg.findIndex(l => l.startsWith('Error'));
    throw new Error(i >= 0 ? msg.slice(i, i + 3).join(' ') : msg.slice(-3).join(' '));
  }
}

mkdirSync(SAIDA, { recursive: true });
const gerados = new Set();
const falhas = [];
let total = 0;

for (const arquivo of markdowns(RAIZ)) {
  const linhas = readFileSync(arquivo, 'utf8').split(/\r?\n/);
  const saida = [];
  let n = 0;
  let mudou = false;
  for (let i = 0; i < linhas.length; i++) {
    saida.push(linhas[i]);
    if (linhas[i].trim() !== '```mermaid') continue;
    const fonte = [];
    i++;
    while (i < linhas.length && linhas[i].trim() !== '```') { fonte.push(linhas[i]); saida.push(linhas[i]); i++; }
    saida.push(linhas[i] ?? '```');
    n++;
    total++;
    const svg = nomeDoSvg(arquivo, n);
    try {
      renderizar(fonte.join('\n'), join(SAIDA, svg));
      gerados.add(svg);
    } catch (e) {
      falhas.push(`${relative(RAIZ, arquivo)} (diagrama ${n}): ${e.message}`);
      continue;
    }
    const link = posix.join(relative(dirname(arquivo), SAIDA).split(sep).join('/') || '.', svg);
    const linha = `<!-- svg: ${svg} --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](${link})</sub>`;
    // Troca o link antigo, se houver; senão, insere depois de uma linha em branco
    let j = i + 1;
    while (j < linhas.length && linhas[j].trim() === '') j++;
    if (j < linhas.length && MARCA.test(linhas[j])) {
      if (linhas[j] !== linha) mudou = true;
      saida.push('', linha);
      i = j;
    } else {
      saida.push('', linha);
      mudou = true;
    }
  }
  if (mudou) writeFileSync(arquivo, saida.join('\n'));
}

for (const nome of readdirSync(SAIDA)) if (nome.endsWith('.svg') && !gerados.has(nome)) rmSync(join(SAIDA, nome));

console.log(`${gerados.size} de ${total} diagramas gerados em docs/diagramas/`);
if (falhas.length) { console.error('Falharam:\n- ' + falhas.join('\n- ')); process.exit(1); }
