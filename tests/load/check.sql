-- after a load test, does the ledger still add up?
SELECT (SELECT count(*) FROM "PaymentProposals")                                        AS proposals,
       (SELECT count(*) FROM "JournalEntries" WHERE "Kind" = 'Payment')                 AS payments,
       (SELECT count(*) FROM (SELECT 1 FROM "PaymentProposals" GROUP BY "InvoiceId" HAVING count(*) > 1) d) AS invoices_with_two_proposals,
       (SELECT coalesce(sum("Amount"), 0) FROM "LedgerEntries")                         AS sum_of_the_ledger;