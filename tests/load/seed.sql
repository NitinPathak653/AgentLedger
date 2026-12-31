-- 200 vendors, 20 agents and 60,000 matched invoices of 10 EUR, for the database agentledger_load only.
-- The ids are simple on purpose, so that the k6 script can calculate them.
\set ON_ERROR_STOP on
SELECT current_database() = 'agentledger_load' AS right_place \gset
\if :right_place
\else
  \echo 'This is not agentledger_load. Nothing was changed.'
  \quit
\endif

INSERT INTO "Vendors" ("Id", "Name", "ApprovedBankAccount", "BankAccountChangedAt", "IsActive")
SELECT format('00000000-0000-4000-9000-%s', lpad(n::text, 12, '0'))::uuid, 'Load Vendor ' || n, 'DE00' || lpad(n::text, 18, '0'), now() - interval '1 year', true
FROM generate_series(0, 199) n;

INSERT INTO "AgentPolicies" ("Id", "RequestedBy", "Currency", "HumanReviewThreshold", "MaxSinglePayment", "DailyBudget", "IsEnabled")
SELECT gen_random_uuid(), 'agent:load-' || n, 'EUR', 5000, 25000, 100000000, true
FROM generate_series(0, 19) n;

INSERT INTO "Invoices" ("Id", "VendorId", "InvoiceNumber", "PoNumber", "InvoiceDate", "Status", "Discount", "Total", "Currency")
SELECT format('00000000-0000-4000-8000-%s', lpad(n::text, 12, '0'))::uuid,
       format('00000000-0000-4000-9000-%s', lpad((n % 200)::text, 12, '0'))::uuid,
       'LOAD-' || n, 'PO-LOAD', current_date, 'Matched', 0, 10, 'EUR'
FROM generate_series(0, 59999) n;

INSERT INTO "InvoiceLines" ("Id", "ItemCode", "Description", "Quantity", "InvoiceId", "UnitPrice", "Currency")
SELECT gen_random_uuid(), 'ITEM', 'One item', 1, format('00000000-0000-4000-8000-%s', lpad(n::text, 12, '0'))::uuid, 10, 'EUR'
FROM generate_series(0, 59999) n;

ANALYZE;