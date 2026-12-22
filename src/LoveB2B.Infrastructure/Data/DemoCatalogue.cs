using LoveB2B.Domain.Catalogue;

namespace LoveB2B.Infrastructure.Data;

/// <summary>
/// A realistic packaging wholesaler's catalogue for the demo deployment: about 120 products in
/// eight sections. Brands are invented. Stock levels are fixed per SKU so the demo is repeatable.
/// </summary>
public static class DemoCatalogue
{
    private sealed record Line(string Sku, string Name, string Unit, string Pack, string Brand, decimal Price, string Description);

    public static (List<Category> Categories, List<Product> Products) Build()
    {
        var categories = new List<Category>();
        var products = new List<Product>();
        var order = 0;

        Category Section(string name) { var c = new Category { Name = name, Slug = Category.ToSlug(name), SortOrder = order++ }; categories.Add(c); return c; }
        Category Sub(Category parent, string name) { var c = new Category { Name = name, Slug = Category.ToSlug($"{parent.Name} {name}"), ParentId = parent.Id, SortOrder = order++ }; categories.Add(c); return c; }
        void Add(Category c, IEnumerable<Line> lines) => products.AddRange(lines.Select(l => new Product
        {
            Sku = l.Sku, Name = l.Name, Unit = l.Unit, PackSize = l.Pack, Brand = l.Brand, BasePrice = l.Price,
            Description = l.Description, CategoryId = c.Id, StockQuantity = Stock(l.Sku),
        }));

        // Packing tape
        var packing = Section("Packing tape");
        Add(Sub(packing, "Polypropylene tape"),
            from w in new[] { 25, 38, 48, 50, 75 }
            from len in new[] { 66, 132 }
            from colour in new[] { ("", "clear"), ("B", "buff") }
            let sku = $"PT{colour.Item1}-{w}-{len}"
            select new Line(sku, $"Polypropylene tape {w}mm x {len}m, {colour.Item2}", "roll", "Box of 36 rolls", "Hallam",
                sku == "PT-48-66" ? 1.95m : Math.Round(0.6m + w * 0.022m + len * 0.004m + (colour.Item1 == "B" ? 0.05m : 0), 2),
                $"Low-noise acrylic polypropylene tape for sealing cartons up to 25kg. {colour.Item2[..1].ToUpper() + colour.Item2[1..]}, 40 micron."));
        Add(Sub(packing, "Vinyl tape"),
            from w in new[] { 48, 50 }
            from colour in new[] { "brown", "clear", "white" }
            select new Line($"VT-{w}-{colour[..2].ToUpper()}", $"Vinyl tape {w}mm x 66m, {colour}", "roll", "Box of 36 rolls", "Hallam",
                Math.Round(2.10m + w * 0.01m, 2), "Quiet-unwind PVC tape that holds in cold stores and on recycled board."));
        Add(Sub(packing, "Paper tape"), new[]
        {
            new Line("KR-50-50", "Kraft paper tape 50mm x 50m", "roll", "Box of 24 rolls", "Linwood", 3.40m, "Plastic-free kraft tape with natural rubber adhesive. Recyclable with the box."),
            new Line("KR-72-50", "Kraft paper tape 72mm x 50m", "roll", "Box of 16 rolls", "Linwood", 4.60m, "Wide plastic-free kraft tape for heavier cartons."),
            new Line("GP-70-184", "Gummed paper tape 70mm x 184m", "roll", "Box of 10 rolls", "Linwood", 6.85m, "Water-activated tape that bonds into the board fibres. Needs a gummed tape dispenser."),
            new Line("RG-70-184", "Reinforced gummed tape 70mm x 184m", "roll", "Box of 10 rolls", "Linwood", 9.40m, "Glass-fibre reinforced gummed tape for heavy or high-value shipments."),
        });
        Add(Sub(packing, "Printed tape"),
            from msg in new[] { ("FR", "FRAGILE"), ("HC", "HANDLE WITH CARE"), ("TE", "TAMPER EVIDENT") }
            select new Line($"PP-{msg.Item1}-48", $"Printed tape \"{msg.Item2}\" 48mm x 66m", "roll", "Box of 36 rolls", "Hallam", 2.35m,
                "Red print on white polypropylene. Custom printing available on request."));

        // Specialist tape
        var specialist = Section("Specialist tape");
        Add(Sub(specialist, "Masking tape"),
            from w in new[] { 19, 25, 38, 48 }
            select new Line($"MK-{w}-50", $"Masking tape {w}mm x 50m", "roll", $"Pack of {(w < 30 ? 48 : 24)} rolls", "Kestrel",
                w == 25 ? 1.20m : Math.Round(0.55m + w * 0.026m, 2), "General-purpose crepe masking tape. Removes cleanly within 7 days."));
        Add(Sub(specialist, "Double-sided tape"),
            from w in new[] { 12, 25, 50 }
            select new Line($"DS-{w}-50", $"Double-sided tissue tape {w}mm x 50m", "roll", "Pack of 12 rolls", "Kestrel",
                Math.Round(1.30m + w * 0.07m, 2), "Thin tissue carrier with strong acrylic adhesive for mounting and splicing."));
        Add(Sub(specialist, "Duct and gaffer tape"), new[]
        {
            new Line("DT-48-50-S", "Duct tape 48mm x 50m, silver", "roll", "Box of 24 rolls", "Kestrel", 3.95m, "Cloth-backed, tears by hand, weather resistant."),
            new Line("DT-48-50-B", "Duct tape 48mm x 50m, black", "roll", "Box of 24 rolls", "Kestrel", 3.95m, "Cloth-backed, tears by hand, weather resistant."),
            new Line("GT-50-50-B", "Gaffer tape 50mm x 50m, matt black", "roll", "Box of 24 rolls", "Kestrel", 6.20m, "Matt, non-reflective, removes without residue. Stage and events."),
        });
        Add(Sub(specialist, "Floor marking tape"),
            from c in new[] { ("Y", "yellow"), ("W", "white"), ("R", "red"), ("G", "green"), ("B", "blue"), ("YB", "yellow and black hazard") }
            select new Line($"FM-50-33-{c.Item1}", $"Floor marking tape 50mm x 33m, {c.Item2}", "roll", "Pack of 6 rolls", "Kestrel",
                c.Item1 == "YB" ? 6.40m : 5.10m, "Heavy-duty PVC for marking walkways and bays. Withstands forklift traffic."));

        // Boxes and cartons
        var boxes = Section("Boxes and cartons");
        var sizes = new[] { (152, 152, 152), (203, 152, 152), (254, 254, 254), (305, 229, 229), (305, 305, 305), (381, 305, 305), (457, 305, 305), (457, 457, 457), (610, 457, 457) };
        Add(Sub(boxes, "Single wall"),
            from s in sizes
            select new Line($"SW-{s.Item1}{s.Item2}{s.Item3}", $"Single wall box {s.Item1} x {s.Item2} x {s.Item3}mm", "box", "Bundle of 25",
                "Northfold", Math.Round(0.12m + (s.Item1 + s.Item2 + s.Item3) * 0.0009m, 2), "Brown single wall C-flute carton for light goods up to 10kg."));
        Add(Sub(boxes, "Double wall"),
            from s in sizes.Skip(3)
            select new Line($"DW-{s.Item1}{s.Item2}{s.Item3}", $"Double wall box {s.Item1} x {s.Item2} x {s.Item3}mm", "box", "Bundle of 15",
                "Northfold", Math.Round(0.30m + (s.Item1 + s.Item2 + s.Item3) * 0.0016m, 2), "Brown double wall BC-flute carton for heavy goods up to 30kg."));
        Add(Sub(boxes, "Removal and archive"), new[]
        {
            new Line("RB-L", "Removal box, large 457 x 457 x 457mm", "box", "Bundle of 10", "Northfold", 2.15m, "Double wall with hand holes, printed with contents panel."),
            new Line("RB-M", "Removal box, medium 457 x 305 x 305mm", "box", "Bundle of 10", "Northfold", 1.70m, "Double wall with hand holes, printed with contents panel."),
            new Line("RB-B", "Book box 381 x 305 x 254mm", "box", "Bundle of 10", "Northfold", 1.45m, "Small, strong double wall box for books and heavy items."),
            new Line("WR-1", "Wardrobe box with hanging rail", "box", "Single", "Northfold", 9.80m, "Tall double wall box with metal rail. Holds about 60cm of clothes."),
            new Line("AR-1", "Archive box, lift-off lid", "box", "Bundle of 10", "Northfold", 1.95m, "Holds A4 lever arch files. Lid included."),
        });

        // Mailing
        var mailing = Section("Mailing");
        Add(Sub(mailing, "Poly mailing bags"),
            from s in new[] { ("165x230", 0.04m), ("250x350", 0.06m), ("305x405", 0.08m), ("400x525", 0.12m), ("500x700", 0.19m) }
            from c in new[] { ("G", "grey"), ("W", "white") }
            select new Line($"PM-{s.Item1}-{c.Item1}", $"Poly mailing bag {s.Item1.Replace("x", " x ")}mm, {c.Item2}", "bag", "Box of 500", "Sealwise",
                s.Item2, "Opaque co-extruded mailer with peel-and-seal strip. 60 micron."));
        Add(Sub(mailing, "Padded envelopes"),
            from s in new[] { ("A", "110x160", 0.11m), ("C", "150x210", 0.14m), ("D", "180x260", 0.17m), ("E", "220x260", 0.20m), ("H", "270x360", 0.27m) }
            select new Line($"PE-{s.Item1}", $"Padded envelope size {s.Item1}, {s.Item2.Replace("x", " x ")}mm", "envelope", "Box of 100", "Sealwise",
                s.Item3, "Gold kraft envelope lined with bubble. Self-seal flap."));
        Add(Sub(mailing, "Board-backed envelopes"),
            from s in new[] { ("C5", 0.21m), ("C4", 0.29m), ("A3", 0.48m) }
            select new Line($"BB-{s.Item1}", $"Board-backed envelope {s.Item1}", "envelope", "Box of 125", "Sealwise",
                s.Item2, "Manilla envelope with rigid board back and \"Please do not bend\" print."));

        // Protective packaging
        var protective = Section("Protective packaging");
        Add(Sub(protective, "Bubble wrap"),
            from w in new[] { 300, 500, 750, 1000, 1500 }
            from b in new[] { ("S", "small bubble", 100), ("L", "large bubble", 50) }
            select new Line($"BW-{w}-{b.Item1}", $"Bubble wrap {w}mm x {b.Item3}m, {b.Item2}", "roll", "Single roll", "Cushion Co",
                Math.Round(w * 0.0062m + (b.Item1 == "L" ? 1.10m : 0.50m), 2), "Recyclable LDPE bubble wrap on a cardboard core."));
        Add(Sub(protective, "Paper and void fill"), new[]
        {
            new Line("KP-750", "Kraft paper roll 750mm x 225m, 90gsm", "roll", "Single roll", "Linwood", 24.50m, "Brown kraft for wrapping and void fill. Fits most paper dispensers."),
            new Line("KP-900", "Kraft paper roll 900mm x 225m, 90gsm", "roll", "Single roll", "Linwood", 28.90m, "Wide brown kraft for wrapping furniture and large items."),
            new Line("NP-500", "Packing paper sheets 500 x 750mm", "pack", "10kg pack", "Linwood", 19.75m, "Unprinted newsprint for wrapping crockery and glassware."),
            new Line("LF-15", "Loose fill chips, 15 cubic feet", "bag", "Single bag", "Cushion Co", 17.20m, "Biodegradable starch-based loose fill."),
            new Line("HC-500", "Honeycomb paper wrap 500mm x 250m", "roll", "Single roll", "Linwood", 46.00m, "Expanding kraft wrap; a plastic-free alternative to bubble wrap."),
        });
        Add(Sub(protective, "Foam"),
            from s in new[] { ("FW-500", "Foam wrap 500mm x 200m, 1mm", 13.40m), ("FW-1000", "Foam wrap 1000mm x 200m, 1mm", 24.90m), ("FC-50", "Foam corner protectors, 50mm", 7.80m) }
            select new Line(s.Item1, s.Item2, s.Item1.StartsWith("FC") ? "pack" : "roll", s.Item1.StartsWith("FC") ? "Pack of 100" : "Single roll", "Cushion Co",
                s.Item3, "Soft polyethylene foam that will not mark polished surfaces."));

        // Pallet wrap and strapping
        var pallet = Section("Pallet wrap and strapping");
        Add(Sub(pallet, "Stretch film"),
            from f in new[] { ("SF-400-C", "Hand stretch film 400mm x 250m, clear", 6.10m, "Pack of 6 rolls"), ("SF-400-B", "Hand stretch film 400mm x 250m, black", 6.60m, "Pack of 6 rolls"),
                               ("SF-500-C", "Hand stretch film 500mm x 250m, clear", 7.30m, "Pack of 6 rolls"), ("SF-100-C", "Mini stretch film 100mm x 150m", 1.90m, "Pack of 12 rolls"),
                               ("SM-500-C", "Machine stretch film 500mm x 1500m", 32.00m, "Single roll") }
            select new Line(f.Item1, f.Item2, "roll", f.Item4, "Hallam", f.Item3, "Cast stretch film with one-side cling. 17 micron hand, 23 micron machine."));
        Add(Sub(pallet, "Strapping"), new[]
        {
            new Line("PPS-12", "Polypropylene strapping 12mm x 1000m", "coil", "Single coil", "Hallam", 11.90m, "Hand-grade PP strapping for light to medium loads."),
            new Line("PPS-16", "Polypropylene strapping 16mm x 1000m", "coil", "Single coil", "Hallam", 16.40m, "Machine-grade PP strapping for heavy loads."),
            new Line("WB-13", "Wire buckles for 13mm strapping", "box", "Box of 1000", "Hallam", 18.50m, "Galvanised wire buckles; no tool needed."),
            new Line("SS-13", "Metal seals for 13mm strapping", "box", "Box of 2000", "Hallam", 21.00m, "Open push-on seals for crimping."),
            new Line("SD-1", "Strapping dispenser trolley", "each", "Single", "Hallam", 89.00m, "Mobile dispenser with tool tray. Takes 200mm and 406mm cores."),
            new Line("EP-50-1000", "Edge protector 50 x 50mm x 1000mm", "each", "Pack of 50", "Northfold", 0.58m, "Laminated board edge protectors to stop strapping cutting the load."),
        });

        // Labels
        var labels = Section("Labels");
        Add(Sub(labels, "Address and shipping labels"),
            from l in new[] { ("LB-1", "1 per sheet A4 labels", 13.80m), ("LB-2", "2 per sheet A4 labels", 13.80m), ("LB-4", "4 per sheet A4 labels", 14.10m),
                               ("LB-8", "8 per sheet A4 labels", 14.10m), ("LB-21", "21 per sheet A4 labels", 14.40m),
                               ("TL-100150", "Thermal labels 100 x 150mm, 1000 per roll", 9.60m) }
            select new Line(l.Item1, l.Item2, l.Item1.StartsWith("TL") ? "roll" : "box", l.Item1.StartsWith("TL") ? "Single roll" : "Box of 500 sheets", "Sealwise",
                l.Item3, l.Item1.StartsWith("TL") ? "Direct thermal labels for Zebra-type courier printers." : "Permanent adhesive, for laser and inkjet printers."));
        Add(Sub(labels, "Warning labels"),
            from w in new[] { ("FRAGILE", "WL-FR"), ("THIS WAY UP", "WL-TU"), ("HEAVY", "WL-HV"), ("KEEP DRY", "WL-KD") }
            select new Line(w.Item2, $"Warning labels \"{w.Item1}\" 100 x 50mm", "roll", "Roll of 1000", "Sealwise", 7.20m,
                "Bold printed warning labels on a roll for fast application."));

        // Dispensers and tools
        var tools = Section("Dispensers and tools");
        Add(Sub(tools, "Tape dispensers"), new[]
        {
            new Line("TG-50", "Tape gun for 50mm tape", "each", "Single", "Hallam", 6.95m, "Pistol-grip dispenser with brake and blade guard."),
            new Line("TG-75", "Tape gun for 75mm tape", "each", "Single", "Hallam", 11.50m, "Wide dispenser for 75mm tape."),
            new Line("TG-Q", "Quiet tape gun for 50mm tape", "each", "Single", "Hallam", 12.40m, "Low-noise dispenser for shared offices and studios."),
            new Line("GD-M", "Manual gummed tape dispenser", "each", "Single", "Linwood", 74.00m, "Lever-operated water-activated tape dispenser."),
            new Line("DD-25", "Desktop dispenser for 25mm tape", "each", "Single", "Kestrel", 8.30m, "Weighted desk dispenser for masking and double-sided tape."),
        });
        Add(Sub(tools, "Cutters and accessories"), new[]
        {
            new Line("BC-18", "Safety box cutter, 18mm blade", "each", "Single", "Kestrel", 3.80m, "Retracting blade cutter with belt clip."),
            new Line("BC-SB", "Spare blades for 18mm cutters", "pack", "Pack of 10", "Kestrel", 2.40m, "Snap-off carbon steel blades."),
            new Line("MS-1", "Packing table marker pens, black", "pack", "Pack of 12", "Kestrel", 5.60m, "Permanent chisel-tip markers for boxes."),
            new Line("SFD-1", "Stretch film hand dispenser", "each", "Single", "Hallam", 14.90m, "Adjustable tension handle; saves film and wrists."),
        });

        return (categories, products);
    }

    /// <summary>Repeatable stock levels: about one product in eleven is out of stock.</summary>
    private static int Stock(string sku)
    {
        var hash = sku.Aggregate(17, (h, c) => unchecked(h * 31 + c));
        var n = Math.Abs(hash % 1000);
        return n % 11 == 0 ? 0 : 20 + n * 3;
    }
}
