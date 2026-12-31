// how many proposals can the API take? Every request pays another invoice.
//   k6 run -e RUN=1 -e RATE=100 tests/load/propose.js
import http from 'k6/http';
import { check } from 'k6';
import exec from 'k6/execution';

const run = Number(__ENV.RUN);                // 0 to 11. Each run gets 5,000 invoices of its own.
const rate = Number(__ENV.RATE || 100);       // proposals per second
const seconds = Number(__ENV.TIME || 20);
const agents = Number(__ENV.AGENTS || 20);

if (!(run >= 0 && run <= 11)) throw new Error('Say which run this is, for example -e RUN=1. Every run needs a new number, from 0 to 11.');
if (rate * seconds > 5000) throw new Error('RATE x TIME can be 5,000 at most.');

export const options = {
  scenarios: {
    propose: {
      executor: 'constant-arrival-rate', // new requests come at this rate, also when the API is slow, as in real life
      rate, timeUnit: '1s', duration: `${seconds}s`,
      preAllocatedVUs: 100, maxVUs: 300,
    },
  },
  summaryTrendStats: ['med', 'p(95)', 'p(99)', 'max'],
  thresholds: {
    checks: ['rate==1'],                // every answer is right
    http_req_duration: ['p(99)<250'],   // 99 of 100 answers come within 250 ms
    dropped_iterations: ['count==0'],   // k6 could really send as much as we asked for
  },
};

export default function () {
  const n = run * 5000 + exec.scenario.iterationInTest;
  const invoiceId = `00000000-0000-4000-8000-${String(n).padStart(12, '0')}`; // see seed.sql

  const response = http.post('http://localhost:5199/payment-proposals',
    JSON.stringify({ invoiceId, justification: 'Load test' }),
    {
      headers: {
        'Content-Type': 'application/json',
        'Authorization': 'Bearer load-test-only',
        'X-Requested-By': `agent:load-${n % agents}`,
        'Idempotency-Key': `load-${n}`,
      },
    });

  check(response, {
    'paid': r => r.status === 201 && r.json('status') === 'AutoApproved',
    'really new': r => !r.headers['Idempotency-Replayed'], // a replay would be fast and would prove nothing
  });
}