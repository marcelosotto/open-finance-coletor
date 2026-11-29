// Carga de ponta a ponta (spec 010, research R5): o mesmo ritmo, ao mesmo tempo, direto no proxy do Simulator e
// pelo gateway do Coletor. A diferença dos p99 é o que o gateway acrescenta (RNF01).
//
// Roda no contêiner "k6" do compose de carga: docker compose ... run --rm k6 run /carga/gateway.js
// Variáveis: RITMO (chamadas por segundo em cada caminho, padrão 150) e DURACAO (padrão 5m).
import http from 'k6/http';
import { SharedArray } from 'k6/data';
import { Counter } from 'k6/metrics';

const RITMO = parseInt(__ENV.RITMO || '150', 10);
const DURACAO = __ENV.DURACAO || '5m';
const PASTA = __ENV.PASTA || '/carga/saida';
const GATEWAY = __ENV.GATEWAY || 'http://coletor:8080/gateway';
const PROXY = __ENV.PROXY || 'http://simulator:8080/proxy';
// O proxy do Simulator só exige um Bearer não vazio e troca pelo token do consentimento. Valor fictício do local.
const TOKEN = __ENV.TOKEN || 'token-da-carga-local';

// Rotas de leitura que o mundo virtual atende e que estão no catálogo do Coletor.
const ROTAS = [
  '/open-banking/accounts/v2/accounts',
  '/open-banking/resources/v3/resources',
];

const listaDoGateway = new SharedArray('gateway', () => JSON.parse(open(`${PASTA}/consentimentos-gateway.json`)));
const listaDireta = new SharedArray('direto', () => JSON.parse(open(`${PASTA}/consentimentos-direto.json`)));

const VUS = Math.max(50, Math.ceil(RITMO / 5));

function cenario(funcao) {
  return {
    executor: 'constant-arrival-rate',
    exec: funcao,
    rate: RITMO,
    timeUnit: '1s',
    duration: DURACAO,
    preAllocatedVUs: VUS,
    maxVUs: VUS * 4,
    tags: { caminho: funcao },
  };
}

export const options = {
  discardResponseBodies: true,
  scenarios: {
    direto: cenario('direto'),
    gateway: cenario('gateway'),
  },
  // Submétricas por caminho, para o resumo trazer p50, p95 e p99 de cada um.
  thresholds: {
    'http_req_duration{caminho:direto}': ['p(99)>=0'],
    'http_req_duration{caminho:gateway}': ['p(99)>=0'],
    'http_reqs{caminho:direto}': ['count>=0'],
    'http_reqs{caminho:gateway}': ['count>=0'],
    'erros{caminho:direto}': ['count>=0'],
    'erros{caminho:gateway}': ['count>=0'],
    'dropped_iterations{scenario:direto}': ['count>=0'],
    'dropped_iterations{scenario:gateway}': ['count>=0'],
  },
  summaryTrendStats: ['p(50)', 'p(95)', 'p(99)', 'max'],
};

const erros = new Counter('erros');
const porStatus = {};
for (const caminho of ['direto', 'gateway']) {
  porStatus[caminho] = {};
  for (const status of ['200', '403', '404', '422', '423', '429', '500', '502', '503', '504', '529', '0']) {
    porStatus[caminho][status] = new Counter(`status_${caminho}_${status}`);
  }
}

// Um UUID v4 por chamada, para o x-fapi-interaction-id que a spec oficial exige.
function uuid() {
  return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, (c) => {
    const r = Math.floor(Math.random() * 16);
    return (c === 'x' ? r : (r & 0x3) | 0x8).toString(16);
  });
}

function chamar(caminho, base, lista) {
  const consentimento = lista[Math.floor(Math.random() * lista.length)];
  const rota = ROTAS[Math.floor(Math.random() * ROTAS.length)];
  const resposta = http.get(`${base}/${encodeURIComponent(consentimento.consentId)}${rota}`, {
    headers: { Authorization: `Bearer ${TOKEN}`, 'x-fapi-interaction-id': uuid() },
    timeout: '15s',
    tags: { caminho, name: rota },
  });
  // Erro da carga: falha de rede, timeout ou 5XX. 4XX é resposta do banco, não erro (spec, casos de borda).
  if (resposta.status === 0 || resposta.status >= 500) {
    erros.add(1, { caminho });
  }
  const contador = porStatus[caminho][String(resposta.status)];
  if (contador) {
    contador.add(1);
  }
}

export function direto() {
  chamar('direto', PROXY, listaDireta);
}

export function gateway() {
  chamar('gateway', GATEWAY, listaDoGateway);
}

function segundos(texto) {
  const partes = /^(?:(\d+)h)?(?:(\d+)m)?(?:(\d+)s)?$/.exec(texto);
  if (!partes) {
    return parseInt(texto, 10);
  }
  return (parseInt(partes[1] || '0', 10) * 3600) + (parseInt(partes[2] || '0', 10) * 60) + parseInt(partes[3] || '0', 10);
}

function valor(dados, nome, campo) {
  const metrica = dados.metrics[nome];
  return metrica && metrica.values && metrica.values[campo] !== undefined ? metrica.values[campo] : 0;
}

// O resumo que "carga relatorio" lê (data-model.md, "Resumo da carga").
export function handleSummary(dados) {
  const caminhos = {};
  for (const caminho of ['direto', 'gateway']) {
    const status = {};
    for (const codigo of Object.keys(porStatus[caminho])) {
      const n = valor(dados, `status_${caminho}_${codigo}`, 'count');
      if (n > 0) {
        status[codigo] = n;
      }
    }
    caminhos[caminho] = {
      chamadas: valor(dados, `http_reqs{caminho:${caminho}}`, 'count'),
      naoSaiu: valor(dados, `dropped_iterations{scenario:${caminho}}`, 'count'),
      erros: valor(dados, `erros{caminho:${caminho}}`, 'count'),
      p50: valor(dados, `http_req_duration{caminho:${caminho}}`, 'p(50)'),
      p95: valor(dados, `http_req_duration{caminho:${caminho}}`, 'p(95)'),
      p99: valor(dados, `http_req_duration{caminho:${caminho}}`, 'p(99)'),
      porStatus: status,
    };
  }
  const resumo = { ritmoPedido: RITMO, duracaoSegundos: segundos(DURACAO), caminhos };
  const linhas = ['direto', 'gateway'].map((c) => {
    const r = caminhos[c];
    return `${c.padEnd(8)} chamadas ${r.chamadas}  não saíram ${r.naoSaiu}  erros ${r.erros}  p50 ${r.p50.toFixed(1)} ms  p95 ${r.p95.toFixed(1)} ms  p99 ${r.p99.toFixed(1)} ms`;
  });
  return {
    stdout: `\nCarga de ponta a ponta: ${RITMO}/s em cada caminho por ${DURACAO}\n${linhas.join('\n')}\n`,
    [`${PASTA}/resumo-k6.json`]: JSON.stringify(resumo, null, 2),
  };
}
