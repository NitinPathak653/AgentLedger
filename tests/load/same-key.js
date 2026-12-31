// the same request five times at the same moment. Only one of them may create something.
//   k6 run -e RUN=2 tests/load/same-key.js
import http from 'k6/http';
import { check } from 'k6';
import exec from 'k6/execution';

const run = Number(__ENV.RUN);
if (!(run >= 0 && run <= 11)) throw new Error('Say which run this is, for example -e RUN=2. Every run needs a new number, from 0 to 11.');

export const options = {
  scenarios: { storm: { executor: 'shared-iterations', vus: 10, iterations: 500 } },
  summaryTrendStats: ['med', 'p(95)', 'p(99)', 'max'],
  thresholds: { checks: ['rate==1'] },
};

export default function () {
  const n = run * 5000 + exec.scenario.iterationInTest;
  const request = {
    method: 'POST',
    url: 'http://localhost:5199/payment-proposals',
    body: JSON.stringify({ invoiceId: `00000000-0000-4000-8000-${String(n).padStart(12, '0')}`, justification: 'Load test' }),
    params: {
      headers: {
        'Content-Type': 'application/json',
        'Authorization': 'Bearer load-test-only',
        'X-Requested-By': `agent:load-${n % 20}`,
        'Idempotency-Key': `load-${n}`,
      },
    },
  };

  const responses = http.batch([request, request, request, request, request]); // in parallel
  const proposals = new Set(responses.map(r => r.json('proposalId')));

  check(responses, {
    'all five got an answer': all => all.every(r => r.status === 201),
    'all five got the same proposal': () => proposals.size === 1,
    'four of them were replays': all => all.filter(r => r.headers['Idempotency-Replayed'] === 'true').length === 4,
  });
}