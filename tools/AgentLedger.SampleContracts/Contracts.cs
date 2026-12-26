namespace AgentLedger.SampleContracts;

/// <summary>What differs from vendor to vendor. Everything else is the same standard text, as in real life.</summary>
/// <param name="Discount">Null: the contract does not mention early payment.</param>
/// <param name="LateFee">Null: the contract does not mention late payment.</param>
public record Contract(string Vendor, string Date, string Payment, string? Discount, string? LateFee,
    string Prices, string Delivery, string Termination, string? Extra = null)
{
    /// <summary>"Acme Office Supplies" becomes "acme-office-supplies.md".</summary>
    public string FileName => Vendor.ToLowerInvariant().Replace(' ', '-') + ".md";

    public string ToMarkdown()
    {
        (string Heading, string? Text)[] clauses =
        [
            ("Scope", $"{Vendor} (the \"Supplier\") supplies goods and services to AgentLedger Demo Company (the \"Customer\"). Every purchase order that the Customer sends during the term of this agreement is governed by it. If a purchase order and this agreement contradict each other, this agreement applies."),
            ("Orders", "The Customer orders in writing and gives every order a purchase order number. The Supplier confirms or refuses an order within 2 working days. The purchase order number must be printed on every delivery note and on every invoice."),
            ("Prices", Prices),
            ("Payment terms", Payment),
            ("Early payment", Discount),
            ("Late payment", LateFee),
            ("Delivery", Delivery),
            ("Inspection and defects", "The Customer checks each delivery within 5 working days and reports missing or damaged items in writing. The Supplier replaces them at its own cost. Items that were not delivered must not be invoiced."),
            ("Data protection", Extra),
            ("Confidentiality", "Both parties keep the prices and conditions of this agreement secret, during its term and for 2 years after it ends. This does not apply to information that is already public or that the law requires a party to disclose."),
            ("Liability", "Each party is liable without limit for damage caused on purpose or by gross negligence. In all other cases, liability is limited to the total value of the orders of the last 12 months."),
            ("Term and termination", Termination),
            ("Final provisions", "Changes to this agreement must be made in writing and signed by both parties. A change of bank details is only valid after the Customer has confirmed it by telephone, using a number it already knew. If one clause is invalid, the others remain in force."),
        ];

        var body = clauses.Where(c => c.Text is not null)
            .Select((c, i) => $"## {i + 1}. {c.Heading}\n\n{c.Text}\n");
        return $"# Supply agreement: {Vendor}\n\nSigned on {Date} by {Vendor} and AgentLedger Demo Company.\n\n{string.Join('\n', body)}";
    }
}

/// <summary>One contract for each vendor of Step 3. The same idea is often written in different words, on purpose.</summary>
public static class Contracts
{
    public static readonly Contract[] All =
    [
        new("Acme Office Supplies", "14 January 2025",
            Payment: "Invoices are due within 30 days of the invoice date (Net 30). Payment is made by bank transfer to the account in the Customer's vendor records.",
            Discount: "If the Customer pays within 10 days of the invoice date, it may deduct a discount of 2% from the invoice total.",
            LateFee: "If an invoice is paid late, the Supplier may charge a fee of 1.5% of the open amount per month.",
            Prices: "The price of A4 copy paper (PAPER-A4) is capped at 25.00 EUR per box and the price of black toner (TONER-BK) at 95.00 EUR per cartridge until 31 December 2027. All other prices are those of the Supplier's current catalogue.",
            Delivery: "Standard delivery takes 3 working days. Delivery is free for orders above 100.00 EUR; below that, the Supplier charges 6.50 EUR.",
            Termination: "This agreement runs for 3 years. Either party may end it with 3 months' written notice."),
        new("Brightline IT Hardware", "3 March 2025",
            Payment: "The Customer settles each invoice no later than forty-five days after it was issued. Payment is made by bank transfer to the account in the Customer's vendor records.",
            Discount: "Settlement within 14 days entitles the Customer to a reduction of 3% on the invoiced amount.",
            LateFee: "Overdue sums bear interest at 8% per year from the first day after the due date.",
            Prices: "The unit price of the 14-inch business laptop (LAPTOP-14) is fixed at 899.00 EUR for 24 months. Orders of 50 laptops or more in one calendar year receive a volume rebate of 4%, credited in January of the following year.",
            Delivery: "Hardware is shipped within 10 working days. The Supplier insures every shipment until it is handed over at the Customer's reception.",
            Termination: "This agreement has no fixed end date. Either party may end it with 6 months' notice to the end of a quarter."),
        new("Cloudpeak Software", "1 February 2025",
            Payment: "Licence fees are invoiced once a year in advance and are payable within 30 days of the invoice date (Net 30).",
            Discount: null,
            LateFee: "If payment is more than 15 days late, the Supplier may suspend access to the software until the open invoice is paid. No interest is charged.",
            Prices: "A CRM licence (LIC-CRM-1Y) costs 420.00 USD per user and year. A developer tools licence (LIC-DEV-1Y) costs 299.00 USD per year. On renewal, the Supplier may raise prices by at most 3%.",
            Delivery: "Access to the software is provided electronically within 1 working day after the order. The Supplier guarantees an availability of 99.5% per month.",
            Termination: "Licences run for 12 months and renew automatically for another 12 months, unless one party cancels at least 60 days before the renewal date.",
            Extra: LongDataProtection),
        new("Delta Facilities Services", "20 May 2025",
            Payment: "The Supplier invoices at the end of each month. Invoices are payable within 14 days of receipt.",
            Discount: null,
            LateFee: "For each reminder after the due date, the Supplier may charge a flat fee of 40.00 EUR.",
            Prices: "Monthly office cleaning (CLEAN-MONTH) costs 1,850.00 EUR and quarterly window cleaning (WINDOW-QTR) 640.00 EUR. These prices include all materials, travel and service fees. No additional fees may be invoiced.",
            Delivery: "Cleaning takes place on working days between 18:00 and 21:00. If a cleaning is missed, the Supplier repeats it within 2 working days or credits its price.",
            Termination: "This agreement runs for 12 months and may be ended with 4 weeks' notice after that."),
        new("Evergreen Catering", "9 June 2025",
            Payment: "Payment is due 21 days after the date of the invoice.",
            Discount: null,
            LateFee: null,
            Prices: "A team lunch (LUNCH-PP) costs 14.50 GBP per person, with a minimum of 2 persons. Coffee beans (COFFEE-KG) cost 21.00 GBP per kilogram.",
            Delivery: "Meals are delivered between 11:30 and 12:15. An order can be cancelled free of charge until 16:00 on the day before; after that, 50% of the price is due.",
            Termination: "Either party may end this agreement at any time with 30 days' notice."),
        new("Fastlane Couriers", "17 April 2025",
            Payment: "Invoices are due within 7 days, because the Supplier has to pay fuel and tolls in advance.",
            Discount: null,
            LateFee: "After the due date, the Supplier charges 1% of the unpaid amount for every week that has begun.",
            Prices: "A standard parcel (PARCEL-STD) costs 8.90 EUR and a pallet within the EU (PALLET-EU) 145.00 EUR. A fuel surcharge of at most 5% may be added if the average diesel price rises above 2.00 EUR per litre.",
            Delivery: "Parcels arrive within 2 working days and pallets within 4 working days. If a shipment is late, the Customer pays only half of its price.",
            Termination: "This agreement runs for 1 year and renews for another year unless it is cancelled 2 months before it ends."),
        new("Granite Furniture Co", "28 August 2025",
            Payment: "The Customer pays 30% of the order value when it orders and the rest within 60 days of the invoice date.",
            Discount: "The Customer may deduct 1.5% from the final invoice if it transfers the money no later than 20 days after the invoice date.",
            LateFee: "Late payments are subject to a charge of 1% per month.",
            Prices: "The sit-stand desk (DESK-SIT) costs 549.00 EUR and the ergonomic chair (CHAIR-ERGO) 329.00 EUR, including assembly. Prices may change once a year, on 1 January, by no more than 4%.",
            Delivery: "Furniture is delivered and assembled within 6 weeks. The Supplier takes the packaging away.",
            Termination: "This agreement runs until 31 August 2028. It ends automatically and does not renew."),
        new("Harbor Print Works", "11 November 2025",
            Payment: "Payment terms are Net 30 from the date of the invoice, in Indian rupees.",
            Discount: "A 2.5% discount applies to invoices above 100,000.00 INR that are paid within 7 days.",
            LateFee: "Interest of 12% per year is added to amounts that are not paid on time.",
            Prices: "1,000 brochures (BROCHURE-1K) cost 18,500.00 INR and 500 business cards (CARDS-500) 2,400.00 INR. Changes to a design after approval cost 1,200.00 INR each.",
            Delivery: "Printing takes 8 working days after the Customer has approved the proof. The printed quantity may differ from the order by up to 2%, but only the delivered quantity is invoiced.",
            Termination: "Either party may end this agreement with 2 months' written notice."),
        new("Northwind Logistics", "6 February 2025",
            Payment: "Freight invoices are payable within 30 days (Net 30). Storage is invoiced monthly in advance and payable within 10 days.",
            Discount: null,
            LateFee: "If an invoice is overdue by more than 30 days, the Supplier may keep stored goods until it has been paid.",
            Prices: "A full truck load within the country (FREIGHT-FTL) costs 1,250.00 EUR. Storage (STORAGE-PLT) costs 18.00 EUR per pallet and month. Waiting time of more than 2 hours costs 60.00 EUR per hour.",
            Delivery: "Trucks are booked at least 48 hours in advance. The Supplier tells the Customer at once if a truck will be more than 1 hour late.",
            Termination: "This agreement runs for 2 years. After that, either party may end it with 3 months' notice."),
        new("Old Mill Packaging", "2 September 2023",
            Payment: "All invoices are payable in advance, before the goods are shipped.",
            Discount: null,
            LateFee: null,
            Prices: "A pack of 100 medium boxes (BOX-M-100) costs 64.00 EUR and 36 rolls of packing tape (TAPE-36) 39.50 EUR.",
            Delivery: "Goods are shipped within 5 working days after payment. The Customer pays the freight.",
            Termination: "This agreement ended on 30 September 2026 and was not renewed."),
    ];

    /// <summary>Longer than one chunk may be, so that the chunker has something to cut.</summary>
    private const string LongDataProtection =
        "The Supplier processes personal data of the Customer's employees only to provide the software. This data consists of names, business email addresses, job titles, login times and the records that users create themselves. The Customer remains the owner of all data that it stores in the software. " +
        "The Supplier stores the data in data centres inside the European Union. It may move data to another region only after the Customer has agreed in writing. Backups are made every night, encrypted, and kept for 35 days. After that they are deleted automatically and cannot be restored. " +
        "The Supplier protects the data with measures that match the state of the art. These include encryption during transport and storage, access rights that are limited to the staff who need them, two-factor login for administrators, and a security test by an independent company once a year. The Customer receives a summary of the test report on request. " +
        "The Supplier may use subcontractors for hosting, email delivery and customer support. It keeps a public list of them and announces every new subcontractor at least 30 days in advance. If the Customer has a good reason to object, and the parties find no solution, the Customer may cancel the affected licences and gets back the fees for the unused months. " +
        "If personal data is lost, stolen or shown to people who should not see it, the Supplier informs the Customer within 48 hours after it learned about the incident. The message describes what happened, which data and how many people are affected, and what the Supplier has done so far. The Supplier helps the Customer to inform the authorities and the people concerned. " +
        "Employees of the Customer have the right to see, correct and delete their data. If they contact the Supplier directly, it forwards the request to the Customer within 3 working days. Support for up to 5 such requests per year is included in the licence fee; further requests cost 90.00 USD per hour. " +
        "When the agreement ends, the Customer can export its data for another 30 days in a common file format. After that, the Supplier deletes all data, except for documents that it must keep by law, and confirms the deletion in writing within 10 working days. " +
        "The Customer may check once a year whether the Supplier keeps to this clause. It announces the check at least 4 weeks in advance and carries it out during normal office hours. Each party bears its own costs, unless the check finds a serious violation; then the Supplier pays for it.";
}