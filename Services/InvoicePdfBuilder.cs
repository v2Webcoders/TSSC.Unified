using iText.IO.Image;
using iText.Kernel.Colors;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Layout;
using iText.Layout.Borders;
using iText.Layout.Element;
using iText.Layout.Properties;
using TSSC.Unified.Models;
using IoFonts = iText.IO.Font.Constants.StandardFonts;

namespace TSSC.Unified.Services;

public static class InvoicePdfBuilder
{
    static readonly DeviceRgb Ink = new(33, 37, 41);      // main text
    static readonly DeviceRgb Muted = new(120, 128, 140);   // labels
    static readonly DeviceRgb Line = new(222, 226, 231);   // hairlines
    static readonly DeviceRgb Panel = new(248, 249, 250);   // very light grey panels
    static readonly DeviceRgb Accent = new(217, 98, 47);     // single accent colour (change here)

    //public static byte[] Build(Invoice inv, TPRegistration reg, string? logoPath = null)
    //{
    //    var inr = new System.Globalization.CultureInfo("en-IN");
    //    var ist = TimeZoneInfo.ConvertTimeFromUtc(inv.GeneratedOn,
    //        TimeZoneInfo.FindSystemTimeZoneById("India Standard Time")); // "Asia/Kolkata" on Linux

    //    using var ms = new MemoryStream();
    //    var pdf = new PdfDocument(new PdfWriter(ms));
    //    var doc = new Document(pdf, PageSize.A4);
    //    doc.SetMargins(40, 44, 36, 44);

    //    var regular = PdfFontFactory.CreateFont(IoFonts.HELVETICA);
    //    var bold = PdfFontFactory.CreateFont(IoFonts.HELVETICA_BOLD);
    //    var italic = PdfFontFactory.CreateFont(IoFonts.HELVETICA_OBLIQUE);
    //    doc.SetFont(regular).SetFontSize(10).SetFontColor(Ink);

    //    string Amt(decimal v) => v.ToString("N2", inr);
    //    Div Space(float h) => new Div().SetHeight(h).SetMargin(0).SetPadding(0);

    //    Paragraph Label(string t) => new Paragraph(t.ToUpperInvariant())
    //        .SetFont(bold).SetFontSize(7.5f).SetFontColor(Muted).SetMargin(0).SetMarginBottom(3);

    //    // ---------- Header ----------
    //    var header = new Table(UnitValue.CreatePercentArray(new float[] { 55, 45 })).UseAllAvailableWidth();

    //    var brand = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0);
    //    if (!string.IsNullOrEmpty(logoPath) && File.Exists(logoPath))
    //        brand.Add(new iText.Layout.Element.Image(ImageDataFactory.Create(logoPath)).SetHeight(34).SetMarginBottom(6));
    //    brand.Add(new Paragraph("Telecom Sector Skill Council").SetFont(bold).SetFontSize(13).SetMargin(0));
    //    brand.Add(new Paragraph("3rd Floor, Plot no. 126, Sector 44, Gurgaon - 122003, Haryana")
    //        .SetFontSize(8).SetFontColor(Muted).SetMargin(0).SetMarginTop(2));
    //    header.AddCell(brand);

    //    var title = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetTextAlignment(TextAlignment.RIGHT);
    //    title.Add(new Paragraph("PROFORMA INVOICE").SetFont(bold).SetFontSize(17).SetMargin(0));
    //    title.Add(new Paragraph(inv.InvoiceNumber).SetFontSize(9).SetFontColor(Muted).SetMargin(0).SetMarginTop(3));
    //    header.AddCell(title);
    //    doc.Add(header);

    //    // short accent bar + hairline
    //    doc.Add(Space(10));
    //    doc.Add(new Div().SetWidth(36).SetHeight(3).SetBackgroundColor(Accent).SetMargin(0));
    //    doc.Add(new Div().SetHeight(0).SetBorderTop(new SolidBorder(Line, 0.75f)).SetMargin(0));
    //    doc.Add(Space(18));

    //    // ---------- Invoice to / details ----------
    //    var info = new Table(UnitValue.CreatePercentArray(new float[] { 55, 45 })).UseAllAvailableWidth();

    //    var billed = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetPaddingRight(20);
    //    billed.Add(Label("Invoice to"));
    //    billed.Add(new Paragraph(reg.OrganizationName).SetFont(bold).SetFontSize(11.5f).SetMargin(0).SetMarginBottom(2));
    //    billed.Add(new Paragraph($"{reg.RegisteredOfficeAddress}, {reg.City}, {reg.District}, {reg.State} - {reg.PinCode}")
    //        .SetFontSize(9).SetFontColor(Muted).SetMargin(0));
    //    info.AddCell(billed);

    //    var meta = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0);
    //    var metaTable = new Table(UnitValue.CreatePercentArray(new float[] { 42, 58 })).UseAllAvailableWidth();
    //    void Meta(string l, string v)
    //    {
    //        metaTable.AddCell(new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetPaddingBottom(4)
    //            .Add(new Paragraph(l).SetFontSize(8.5f).SetFontColor(Muted).SetMargin(0)));
    //        metaTable.AddCell(new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetPaddingBottom(4)
    //            .Add(new Paragraph(v).SetFont(bold).SetFontSize(9).SetMargin(0)));
    //    }
    //    Meta("Invoice date", ist.ToString("dd MMM yyyy"));
    //    Meta("Application ID", $"#{reg.Id}");
    //    if (!string.IsNullOrWhiteSpace(inv.PaymentTransactionId))
    //        Meta("Payment ref", inv.PaymentTransactionId!);
    //    meta.Add(metaTable);
    //    info.AddCell(meta);
    //    doc.Add(info);

    //    doc.Add(Space(22));

    //    // ---------- Items ----------
    //    var items = new Table(UnitValue.CreatePercentArray(new float[] { 6, 54, 8, 16, 16 })).UseAllAvailableWidth();

    //    Cell Head(string t, TextAlignment a) => new Cell()
    //        .Add(new Paragraph(t.ToUpperInvariant()).SetFont(bold).SetFontSize(7.5f).SetFontColor(Muted)
    //            .SetTextAlignment(a).SetMargin(0))
    //        .SetBorder(Border.NO_BORDER).SetBorderBottom(new SolidBorder(Ink, 1f)).SetPadding(6).SetPaddingLeft(0);

    //    items.AddHeaderCell(Head("#", TextAlignment.LEFT));
    //    items.AddHeaderCell(Head("Particulars", TextAlignment.LEFT));
    //    items.AddHeaderCell(Head("Qty", TextAlignment.CENTER));
    //    items.AddHeaderCell(Head("Rate (Rs.)", TextAlignment.RIGHT));
    //    items.AddHeaderCell(Head("Amount (Rs.)", TextAlignment.RIGHT));

    //    Cell Body(string t, TextAlignment a, bool b = false) => new Cell()
    //        .Add(new Paragraph(t).SetFont(b ? bold : regular).SetTextAlignment(a).SetMargin(0))
    //        .SetBorder(Border.NO_BORDER).SetBorderBottom(new SolidBorder(Line, 0.75f)).SetPadding(9).SetPaddingLeft(0);

    //    items.AddCell(Body("1", TextAlignment.LEFT));
    //    var desc = Body($"{reg.MembershipType}", TextAlignment.LEFT, true);
    //    desc.Add(new Paragraph($"Affiliation fee, validity {reg.MembershipDurationYears} year(s)")
    //        .SetFontSize(8.5f).SetFontColor(Muted).SetMargin(0).SetMarginTop(2));
    //    items.AddCell(desc);
    //    items.AddCell(Body("1", TextAlignment.CENTER));
    //    items.AddCell(Body(Amt(inv.TotalAmount), TextAlignment.RIGHT));
    //    items.AddCell(Body(Amt(inv.TotalAmount), TextAlignment.RIGHT));
    //    doc.Add(items);

    //    doc.Add(Space(14));

    //    // ---------- Total ----------
    //    var total = new Table(UnitValue.CreatePercentArray(new float[] { 55, 45 })).UseAllAvailableWidth();

    //    var words = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetPaddingRight(20);
    //    words.Add(Label("Amount in words"));
    //    words.Add(new Paragraph(AmountInWords(inv.TotalAmount)).SetFont(bold).SetFontSize(9).SetMargin(0));
    //    total.AddCell(words);

    //    var totalCell = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetTextAlignment(TextAlignment.RIGHT);
    //    totalCell.Add(new Paragraph("TOTAL").SetFont(bold).SetFontSize(7.5f).SetFontColor(Accent).SetMargin(0));
    //    totalCell.Add(new Paragraph("Rs. " + Amt(inv.TotalAmount)).SetFont(bold).SetFontSize(18).SetMargin(0));
    //    total.AddCell(totalCell);
    //    doc.Add(total);

    //    doc.Add(Space(22));

    //    // ---------- Bank details ----------
    //    var bank = new Table(UnitValue.CreatePercentArray(new float[] { 26, 74 })).UseAllAvailableWidth();
    //    bank.AddCell(new Cell(1, 2).SetBackgroundColor(Panel).SetBorder(Border.NO_BORDER)
    //        .SetPaddingTop(10).SetPaddingLeft(12).SetPaddingBottom(4)
    //        .Add(Label("Please remit electronic payment to")));
    //    void Bank(string l, string v)
    //    {
    //        bank.AddCell(new Cell().SetBackgroundColor(Panel).SetBorder(Border.NO_BORDER)
    //            .SetPadding(0).SetPaddingLeft(12).SetPaddingBottom(3)
    //            .Add(new Paragraph(l).SetFontSize(8.5f).SetFontColor(Muted).SetMargin(0)));
    //        bank.AddCell(new Cell().SetBackgroundColor(Panel).SetBorder(Border.NO_BORDER)
    //            .SetPadding(0).SetPaddingBottom(3)
    //            .Add(new Paragraph(v).SetFont(bold).SetFontSize(9).SetMargin(0)));
    //    }
    //    Bank("Account name", "TELECOM SECTOR SKILL COUNCIL");
    //    Bank("Bank name", "CANARA BANK");                      // TODO real bank
    //    Bank("Account no.", "8657101101117");                       // TODO
    //    Bank("IFSC code", "CNRB0008657");                         // TODO
    //    Bank("Branch", "C-DOT Campus, Chhatarpur, Mehrauli, Delhi - 110031 ");
    //    bank.AddCell(new Cell(1, 2).SetBackgroundColor(Panel).SetBorder(Border.NO_BORDER).SetHeight(6));
    //    doc.Add(bank);

    //    doc.Add(Space(14));

    //    // ---------- PAN / GSTIN / declaration ----------
    //    doc.Add(new Paragraph().SetMargin(0).SetMarginBottom(6)
    //        .Add(new Text("PAN No: ").SetFontColor(Muted).SetFontSize(8.5f))
    //        .Add(new Text("AADAT2942C").SetFont(bold).SetFontSize(8.5f))              // TODO
    //        .Add(new Text("     GSTIN: ").SetFontColor(Muted).SetFontSize(8.5f))
    //        .Add(new Text("06AADAT2942C1ZT").SetFont(bold).SetFontSize(8.5f)));          // TODO

    //    doc.Add(new Paragraph(
    //        "We declare that the above information is true and correct to the best of our knowledge. " +
    //        "For and on behalf of the above-named company. " +
    //        "Original invoice will be raised after completion of work.")
    //        .SetFontSize(8).SetFontColor(Muted).SetMargin(0).SetMarginBottom(4));

    //    doc.Add(new Paragraph("\u201CThis is computer generated invoice no signature required.\u201D")
    //    .SetFont(italic).SetFontSize(8).SetFontColor(Muted).SetMargin(0));

    //    // ---------- Footer ----------
    //    doc.Add(Space(16));
    //    doc.Add(new Div().SetHeight(0).SetBorderTop(new SolidBorder(Line, 0.75f)).SetMargin(0));
    //    doc.Add(new Paragraph("Telecom Sector Skill Council  |  Tel.: +91-124-4148029  |  tssc@tsscindia.com  |  www.tsscindia.com")
    //        .SetFontSize(8).SetFontColor(Muted).SetTextAlignment(TextAlignment.CENTER).SetMargin(0).SetMarginTop(8));

    //    doc.Close();
    //    return ms.ToArray();
    //}


    public static byte[] Build(Invoice inv, TPRegistration reg, string? logoPath = null)
    {
        var inr = new System.Globalization.CultureInfo("en-IN");
        var ist = TimeZoneInfo.ConvertTimeFromUtc(inv.GeneratedOn,
            TimeZoneInfo.FindSystemTimeZoneById("India Standard Time")); // "Asia/Kolkata" on Linux

        using var ms = new MemoryStream();
        var pdf = new PdfDocument(new PdfWriter(ms));
        var doc = new Document(pdf, PageSize.A4);
        doc.SetMargins(40, 44, 36, 44);

        var regular = PdfFontFactory.CreateFont(IoFonts.HELVETICA);
        var bold = PdfFontFactory.CreateFont(IoFonts.HELVETICA_BOLD);
        var italic = PdfFontFactory.CreateFont(IoFonts.HELVETICA_OBLIQUE);
        doc.SetFont(regular).SetFontSize(10).SetFontColor(Ink);

        string Amt(decimal v) => v.ToString("N2", inr);
        Div Space(float h) => new Div().SetHeight(h).SetMargin(0).SetPadding(0);

        Paragraph Label(string t) => new Paragraph(t.ToUpperInvariant())
            .SetFont(bold).SetFontSize(7.5f).SetFontColor(Muted).SetMargin(0).SetMarginBottom(3);

        // ---------- Header ----------
        var header = new Table(UnitValue.CreatePercentArray(new float[] { 55, 45 })).UseAllAvailableWidth();

        var brand = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0);
        if (!string.IsNullOrEmpty(logoPath) && File.Exists(logoPath))
            brand.Add(new iText.Layout.Element.Image(ImageDataFactory.Create(logoPath)).SetHeight(34).SetMarginBottom(6));
        brand.Add(new Paragraph("Telecom Sector Skill Council").SetFont(bold).SetFontSize(13).SetMargin(0));
        brand.Add(new Paragraph("3rd Floor, Plot no. 126, Sector 44, Gurgaon - 122003, Haryana")
            .SetFontSize(8).SetFontColor(Muted).SetMargin(0).SetMarginTop(2));
        header.AddCell(brand);

        var title = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetTextAlignment(TextAlignment.RIGHT);
        title.Add(new Paragraph("PROFORMA INVOICE").SetFont(bold).SetFontSize(17).SetMargin(0));
        title.Add(new Paragraph(inv.InvoiceNumber).SetFontSize(9).SetFontColor(Muted).SetMargin(0).SetMarginTop(3));
        header.AddCell(title);
        doc.Add(header);

        // short accent bar + hairline
        doc.Add(Space(10));
        doc.Add(new Div().SetWidth(36).SetHeight(3).SetBackgroundColor(Accent).SetMargin(0));
        doc.Add(new Div().SetHeight(0).SetBorderTop(new SolidBorder(Line, 0.75f)).SetMargin(0));
        doc.Add(Space(18));

        // ---------- Invoice to / details ----------
        var info = new Table(UnitValue.CreatePercentArray(new float[] { 55, 45 })).UseAllAvailableWidth();

        var billed = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetPaddingRight(20);
        billed.Add(Label("Invoice to"));
        billed.Add(new Paragraph(reg.OrganizationName).SetFont(bold).SetFontSize(11.5f).SetMargin(0).SetMarginBottom(2));
        billed.Add(new Paragraph($"{reg.RegisteredOfficeAddress}, {reg.City}, {reg.District}, {reg.State} - {reg.PinCode}")
            .SetFontSize(9).SetFontColor(Muted).SetMargin(0));
        info.AddCell(billed);

        var meta = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0);
        var metaTable = new Table(UnitValue.CreatePercentArray(new float[] { 42, 58 })).UseAllAvailableWidth();
        void Meta(string l, string v)
        {
            metaTable.AddCell(new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetPaddingBottom(4)
                .Add(new Paragraph(l).SetFontSize(8.5f).SetFontColor(Muted).SetMargin(0)));
            metaTable.AddCell(new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetPaddingBottom(4)
                .Add(new Paragraph(v).SetFont(bold).SetFontSize(9).SetMargin(0)));
        }
        Meta("Invoice date", ist.ToString("dd MMM yyyy"));
        Meta("Application ID", $"#{reg.Id}");
        if (!string.IsNullOrWhiteSpace(inv.PaymentTransactionId))
            Meta("Payment ref", inv.PaymentTransactionId!);
        meta.Add(metaTable);
        info.AddCell(meta);
        doc.Add(info);

        doc.Add(Space(22));

        // ---------- Items ----------
        var items = new Table(UnitValue.CreatePercentArray(new float[] { 6, 54, 8, 16, 16 })).UseAllAvailableWidth();

        Cell Head(string t, TextAlignment a) => new Cell()
            .Add(new Paragraph(t.ToUpperInvariant()).SetFont(bold).SetFontSize(7.5f).SetFontColor(Muted)
                .SetTextAlignment(a).SetMargin(0))
            .SetBorder(Border.NO_BORDER).SetBorderBottom(new SolidBorder(Ink, 1f)).SetPadding(6).SetPaddingLeft(0);

        items.AddHeaderCell(Head("#", TextAlignment.LEFT));
        items.AddHeaderCell(Head("Particulars", TextAlignment.LEFT));
        items.AddHeaderCell(Head("Qty", TextAlignment.CENTER));
        items.AddHeaderCell(Head("Rate (Rs.)", TextAlignment.RIGHT));
        items.AddHeaderCell(Head("Amount (Rs.)", TextAlignment.RIGHT));

        Cell Body(string t, TextAlignment a, bool b = false) => new Cell()
            .Add(new Paragraph(t).SetFont(b ? bold : regular).SetTextAlignment(a).SetMargin(0))
            .SetBorder(Border.NO_BORDER).SetBorderBottom(new SolidBorder(Line, 0.75f)).SetPadding(9).SetPaddingLeft(0);

        items.AddCell(Body("1", TextAlignment.LEFT));
        var desc = Body($"{reg.MembershipType}", TextAlignment.LEFT, true);
        desc.Add(new Paragraph($"Affiliation fee, validity {reg.MembershipDurationYears} year(s)")
            .SetFontSize(8.5f).SetFontColor(Muted).SetMargin(0).SetMarginTop(2));
        items.AddCell(desc);
        items.AddCell(Body("1", TextAlignment.CENTER));
        items.AddCell(Body(Amt(inv.BaseAmount), TextAlignment.RIGHT));
        items.AddCell(Body(Amt(inv.BaseAmount), TextAlignment.RIGHT));
        
        doc.Add(items);
        doc.Add(Space(14));
        // ---------- Total ----------
        var total = new Table(UnitValue.CreatePercentArray(new float[] { 55, 45 })).UseAllAvailableWidth();

        var words = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetPaddingRight(20);
        words.Add(Label("Amount in words"));
        words.Add(new Paragraph(AmountInWords(inv.TotalAmount)).SetFont(bold).SetFontSize(9).SetMargin(0));
        total.AddCell(words);

        var totalCell = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetTextAlignment(TextAlignment.RIGHT);

        totalCell.Add(new Paragraph("Taxable Amount: Rs. " + Amt(inv.BaseAmount))
            .SetFont(regular).SetFontSize(9).SetMargin(0).SetMarginBottom(3));

        totalCell.Add(new Paragraph("GST @ 18%: Rs. " + Amt(inv.GstAmount))
            .SetFont(regular).SetFontSize(9).SetMargin(0).SetMarginBottom(3));

        totalCell.Add(new Paragraph("TOTAL")
            .SetFont(bold).SetFontSize(7.5f).SetFontColor(Accent).SetMargin(0).SetMarginTop(5));

        totalCell.Add(new Paragraph("Rs. " + Amt(inv.TotalAmount))
            .SetFont(bold).SetFontSize(18).SetMargin(0));

        total.AddCell(totalCell);
        doc.Add(total);



        //doc.Add(Space(14));

        //// ---------- Total ----------
        //var total = new Table(UnitValue.CreatePercentArray(new float[] { 55, 45 })).UseAllAvailableWidth();

        //var words = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetPaddingRight(20);
        //words.Add(Label("Amount in words"));
        //words.Add(new Paragraph(AmountInWords(inv.TotalAmount)).SetFont(bold).SetFontSize(9).SetMargin(0));
        //total.AddCell(words);

        //var totalCell = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetTextAlignment(TextAlignment.RIGHT);
        //totalCell.Add(new Paragraph("TOTAL").SetFont(bold).SetFontSize(7.5f).SetFontColor(Accent).SetMargin(0));
        //totalCell.Add(new Paragraph("Rs. " + Amt(inv.TotalAmount)).SetFont(bold).SetFontSize(18).SetMargin(0));
        //total.AddCell(totalCell);
        //doc.Add(total);

        doc.Add(Space(22));

        // ---------- Bank details ----------
        var bank = new Table(UnitValue.CreatePercentArray(new float[] { 26, 74 })).UseAllAvailableWidth();
        bank.AddCell(new Cell(1, 2).SetBackgroundColor(Panel).SetBorder(Border.NO_BORDER)
            .SetPaddingTop(10).SetPaddingLeft(12).SetPaddingBottom(4)
            .Add(Label("Please remit electronic payment to")));
        void Bank(string l, string v)
        {
            bank.AddCell(new Cell().SetBackgroundColor(Panel).SetBorder(Border.NO_BORDER)
                .SetPadding(0).SetPaddingLeft(12).SetPaddingBottom(3)
                .Add(new Paragraph(l).SetFontSize(8.5f).SetFontColor(Muted).SetMargin(0)));
            bank.AddCell(new Cell().SetBackgroundColor(Panel).SetBorder(Border.NO_BORDER)
                .SetPadding(0).SetPaddingBottom(3)
                .Add(new Paragraph(v).SetFont(bold).SetFontSize(9).SetMargin(0)));
        }
        Bank("Account name", "TELECOM SECTOR SKILL COUNCIL");
        Bank("Bank name", "CANARA BANK");                      // TODO real bank
        Bank("Account no.", "8657101101117");                       // TODO
        Bank("IFSC code", "CNRB0008657");                         // TODO
        Bank("Branch", "C-DOT Campus, Chhatarpur, Mehrauli, Delhi - 110031 ");
        bank.AddCell(new Cell(1, 2).SetBackgroundColor(Panel).SetBorder(Border.NO_BORDER).SetHeight(6));
        doc.Add(bank);

        doc.Add(Space(14));

        // ---------- PAN / GSTIN / declaration ----------
        doc.Add(new Paragraph().SetMargin(0).SetMarginBottom(6)
            .Add(new Text("PAN No: ").SetFontColor(Muted).SetFontSize(8.5f))
            .Add(new Text("AADAT2942C").SetFont(bold).SetFontSize(8.5f))              // TODO
            .Add(new Text("     GSTIN: ").SetFontColor(Muted).SetFontSize(8.5f))
            .Add(new Text("06AADAT2942C1ZT").SetFont(bold).SetFontSize(8.5f)));          // TODO

        doc.Add(new Paragraph(
            "We declare that the above information is true and correct to the best of our knowledge. " +
            "For and on behalf of the above-named company. " +
            "Original invoice will be raised after completion of work.")
            .SetFontSize(8).SetFontColor(Muted).SetMargin(0).SetMarginBottom(4));

        doc.Add(new Paragraph("\u201CThis is computer generated invoice no signature required.\u201D")
        .SetFont(italic).SetFontSize(8).SetFontColor(Muted).SetMargin(0));

        // ---------- Footer ----------
        doc.Add(Space(16));
        doc.Add(new Div().SetHeight(0).SetBorderTop(new SolidBorder(Line, 0.75f)).SetMargin(0));
        doc.Add(new Paragraph("Telecom Sector Skill Council  |  Tel.: +91-124-4148029  |  tssc@tsscindia.com  |  www.tsscindia.com")
            .SetFontSize(8).SetFontColor(Muted).SetTextAlignment(TextAlignment.CENTER).SetMargin(0).SetMarginTop(8));

        doc.Close();
        return ms.ToArray();
    }

    public static byte[] BuildTrainerInvoice(
      TrainerInvoice inv,
      TrainerRegistration trainer,
      string? logoPath = null)
    {
        var inr = new System.Globalization.CultureInfo("en-IN");

        using var ms = new MemoryStream();
        var pdf = new PdfDocument(new PdfWriter(ms));
        var doc = new Document(pdf, PageSize.A4);

        doc.SetMargins(40, 44, 36, 44);

        var regular = PdfFontFactory.CreateFont(IoFonts.HELVETICA);
        var bold = PdfFontFactory.CreateFont(IoFonts.HELVETICA_BOLD);
        var italic = PdfFontFactory.CreateFont(IoFonts.HELVETICA_OBLIQUE);

        var ink = new DeviceRgb(33, 37, 41);
        var muted = new DeviceRgb(120, 128, 140);
        var line = new DeviceRgb(222, 226, 231);
        var panel = new DeviceRgb(248, 249, 250);
        var accent = new DeviceRgb(217, 98, 47);

        doc.SetFont(regular).SetFontSize(10).SetFontColor(ink);

        string Amt(decimal value) => value.ToString("N2", inr);

        Div Space(float height) =>
            new Div().SetHeight(height).SetMargin(0).SetPadding(0);

        Paragraph Label(string text) =>
            new Paragraph(text.ToUpperInvariant())
                .SetFont(bold)
                .SetFontSize(7.5f)
                .SetFontColor(muted)
                .SetMargin(0)
                .SetMarginBottom(3);

        // HEADER
        var header = new Table(
            UnitValue.CreatePercentArray(new float[] { 55, 45 }))
            .UseAllAvailableWidth();

        var brand = new Cell()
            .SetBorder(Border.NO_BORDER)
            .SetPadding(0);

        if (!string.IsNullOrWhiteSpace(logoPath) && File.Exists(logoPath))
        {
            brand.Add(
                new iText.Layout.Element.Image(
                    ImageDataFactory.Create(logoPath))
                    .SetHeight(34)
                    .SetMarginBottom(6));
        }

        brand.Add(
            new Paragraph("Telecom Sector Skill Council")
                .SetFont(bold)
                .SetFontSize(13)
                .SetMargin(0));

        brand.Add(
            new Paragraph(
                "3rd Floor, Plot no. 126, Sector 44, Gurgaon - 122003, Haryana")
                .SetFontSize(8)
                .SetFontColor(muted)
                .SetMargin(0)
                .SetMarginTop(2));

        header.AddCell(brand);

        var title = new Cell()
            .SetBorder(Border.NO_BORDER)
            .SetPadding(0)
            .SetTextAlignment(TextAlignment.RIGHT);

        title.Add(
            new Paragraph("PROFORMA INVOICE")
                .SetFont(bold)
                .SetFontSize(17)
                .SetMargin(0));

        title.Add(
            new Paragraph(inv.InvoiceNumber)
                .SetFontSize(9)
                .SetFontColor(muted)
                .SetMargin(0)
                .SetMarginTop(3));

        header.AddCell(title);
        doc.Add(header);

        doc.Add(Space(10));

        doc.Add(
            new Div()
                .SetWidth(36)
                .SetHeight(3)
                .SetBackgroundColor(accent)
                .SetMargin(0));

        doc.Add(
            new Div()
                .SetHeight(0)
                .SetBorderTop(new SolidBorder(line, 0.75f))
                .SetMargin(0));

        doc.Add(Space(18));

        // TRAINER DETAILS
        var info = new Table(
            UnitValue.CreatePercentArray(new float[] { 55, 45 }))
            .UseAllAvailableWidth();

        var billed = new Cell()
            .SetBorder(Border.NO_BORDER)
            .SetPadding(0)
            .SetPaddingRight(20);

        billed.Add(Label("Invoice To"));

        billed.Add(
            new Paragraph(trainer.CandidateName ?? "Trainer")
                .SetFont(bold)
                .SetFontSize(11.5f)
                .SetMargin(0)
                .SetMarginBottom(4));

        billed.Add(
            new Paragraph("Registration No: " +
                (trainer.RegistrationNo ?? "N/A"))
                .SetFontSize(9)
                .SetFontColor(muted)
                .SetMargin(0));

        billed.Add(
            new Paragraph("Email: " + (trainer.Email ?? "N/A"))
                .SetFontSize(9)
                .SetFontColor(muted)
                .SetMargin(0));

        billed.Add(
            new Paragraph("Mobile: " + (trainer.Mobile ?? "N/A"))
                .SetFontSize(9)
                .SetFontColor(muted)
                .SetMargin(0));

        info.AddCell(billed);

        var meta = new Cell()
            .SetBorder(Border.NO_BORDER)
            .SetPadding(0);

        var metaTable = new Table(
            UnitValue.CreatePercentArray(new float[] { 42, 58 }))
            .UseAllAvailableWidth();

        void Meta(string label, string value)
        {
            metaTable.AddCell(
                new Cell()
                    .SetBorder(Border.NO_BORDER)
                    .SetPadding(0)
                    .SetPaddingBottom(5)
                    .Add(new Paragraph(label)
                        .SetFontSize(8.5f)
                        .SetFontColor(muted)
                        .SetMargin(0)));

            metaTable.AddCell(
                new Cell()
                    .SetBorder(Border.NO_BORDER)
                    .SetPadding(0)
                    .SetPaddingBottom(5)
                    .Add(new Paragraph(value)
                        .SetFont(bold)
                        .SetFontSize(9)
                        .SetMargin(0)));
        }

        Meta("Invoice Date", inv.GeneratedOn.ToString("dd MMM yyyy"));
        Meta("Application ID", "#" + trainer.Id);
        Meta("Registration Type", trainer.RegistrationType ?? "N/A");
        Meta("Purpose", trainer.RegistrationPurpose ?? "N/A");

        meta.Add(metaTable);
        info.AddCell(meta);

        doc.Add(info);

        doc.Add(Space(22));

        // PARTICULARS TABLE
        var items = new Table(
            UnitValue.CreatePercentArray(
                new float[] { 8, 52, 10, 15, 15 }))
            .UseAllAvailableWidth();

        Cell Head(string text, TextAlignment alignment)
        {
            return new Cell()
                .Add(new Paragraph(text.ToUpperInvariant())
                    .SetFont(bold)
                    .SetFontSize(7.5f)
                    .SetFontColor(muted)
                    .SetTextAlignment(alignment)
                    .SetMargin(0))
                .SetBorder(Border.NO_BORDER)
                .SetBorderBottom(new SolidBorder(ink, 1f))
                .SetPadding(6)
                .SetPaddingLeft(0);
        }

        Cell Body(string text, TextAlignment alignment, bool isBold = false)
        {
            return new Cell()
                .Add(new Paragraph(text)
                    .SetFont(isBold ? bold : regular)
                    .SetTextAlignment(alignment)
                    .SetMargin(0))
                .SetBorder(Border.NO_BORDER)
                .SetBorderBottom(new SolidBorder(line, 0.75f))
                .SetPadding(9)
                .SetPaddingLeft(0);
        }

        items.AddHeaderCell(Head("#", TextAlignment.LEFT));
        items.AddHeaderCell(Head("Particulars", TextAlignment.LEFT));
        items.AddHeaderCell(Head("Qty", TextAlignment.CENTER));
        items.AddHeaderCell(Head("Rate (Rs.)", TextAlignment.RIGHT));
        items.AddHeaderCell(Head("Amount (Rs.)", TextAlignment.RIGHT));

        items.AddCell(Body("1", TextAlignment.LEFT));

        var description = Body(
            "Trainer Registration Fee",
            TextAlignment.LEFT,
            true);

        description.Add(
            new Paragraph("TOT / TOA Registration")
                .SetFontSize(8.5f)
                .SetFontColor(muted)
                .SetMargin(0)
                .SetMarginTop(2));

        items.AddCell(description);
        items.AddCell(Body("1", TextAlignment.CENTER));
        items.AddCell(Body(Amt(inv.BaseAmount), TextAlignment.RIGHT));
        items.AddCell(Body(Amt(inv.TotalAmount), TextAlignment.RIGHT));

        doc.Add(items);

        doc.Add(Space(16));

        // TOTAL
        var total = new Table(
            UnitValue.CreatePercentArray(new float[] { 55, 45 }))
            .UseAllAvailableWidth();

        var words = new Cell()
            .SetBorder(Border.NO_BORDER)
            .SetPadding(0)
            .SetPaddingRight(20);

        words.Add(Label("Amount in Words"));

        words.Add(
            new Paragraph(AmountInWords(inv.TotalAmount))
                .SetFont(bold)
                .SetFontSize(9)
                .SetMargin(0));

        total.AddCell(words);

        var totalCell = new Cell()
            .SetBorder(Border.NO_BORDER)
            .SetPadding(0)
            .SetTextAlignment(TextAlignment.RIGHT);

        totalCell.Add(
            new Paragraph("TOTAL")
                .SetFont(bold)
                .SetFontSize(7.5f)
                .SetFontColor(accent)
                .SetMargin(0));

        totalCell.Add(
            new Paragraph("Rs. " + Amt(inv.TotalAmount))
                .SetFont(bold)
                .SetFontSize(18)
                .SetMargin(0));

        total.AddCell(totalCell);

        doc.Add(total);

        doc.Add(Space(25));



        // BANK DETAILS
        doc.Add(Space(22));

        var bank = new Table(
            UnitValue.CreatePercentArray(new float[] { 26, 74 }))
            .UseAllAvailableWidth();

        bank.AddCell(
            new Cell(1, 2)
                .SetBackgroundColor(panel)
                .SetBorder(Border.NO_BORDER)
                .SetPaddingTop(10)
                .SetPaddingLeft(12)
                .SetPaddingBottom(5)
                .Add(Label("Please remit electronic payment to")));

        void Bank(string label, string value)
        {
            bank.AddCell(
                new Cell()
                    .SetBackgroundColor(panel)
                    .SetBorder(Border.NO_BORDER)
                    .SetPadding(0)
                    .SetPaddingLeft(12)
                    .SetPaddingBottom(4)
                    .Add(new Paragraph(label)
                        .SetFontSize(8.5f)
                        .SetFontColor(muted)
                        .SetMargin(0)));

            bank.AddCell(
                new Cell()
                    .SetBackgroundColor(panel)
                    .SetBorder(Border.NO_BORDER)
                    .SetPadding(0)
                    .SetPaddingBottom(4)
                    .Add(new Paragraph(value)
                        .SetFont(bold)
                        .SetFontSize(9)
                        .SetMargin(0)));
        }

        Bank("Account name", "TELECOM SECTOR SKILL COUNCIL");
        Bank("Bank name", "CANARA BANK");
        Bank("Account no.", "8657101101117");
        Bank("IFSC code", "CNRB0008657");
        Bank("Branch", "C-DOT Campus, Chhatarpur, Mehrauli, Delhi - 110031");

        bank.AddCell(
            new Cell(1, 2)
                .SetBackgroundColor(panel)
                .SetBorder(Border.NO_BORDER)
                .SetHeight(7));

        doc.Add(bank);

        doc.Add(Space(15));

        // PAN AND GSTIN
        doc.Add(
            new Paragraph()
                .SetMargin(0)
                .SetMarginBottom(7)
                .Add(new Text("PAN No: ")
                    .SetFontColor(muted)
                    .SetFontSize(8.5f))
                .Add(new Text("AADAT2942C")
                    .SetFont(bold)
                    .SetFontSize(8.5f))
                .Add(new Text("     GSTIN: ")
                    .SetFontColor(muted)
                    .SetFontSize(8.5f))
                .Add(new Text("06AADAT2942C1ZT")
                    .SetFont(bold)
                    .SetFontSize(8.5f)));


        // DECLARATION
        doc.Add(
            new Paragraph(
                "We declare that the above information is true and correct to the best of our knowledge. " +
                " For and on behalf of the above-named company. " +
                " Original invoice will be raised after completion of work.")
                .SetFontSize(8)
                .SetFontColor(muted)
                .SetMargin(0)
                .SetMarginBottom(6));

        doc.Add(
            new Paragraph(
                "\"This is a computer generated proforma invoice. " +
                "No signature is required.\"")
                .SetFont(italic)
                .SetFontSize(8)
                .SetFontColor(muted)
                .SetMargin(0));

        // FOOTER
        doc.Add(Space(20));

        doc.Add(
            new Div()
                .SetHeight(0)
                .SetBorderTop(new SolidBorder(line, 0.75f))
                .SetMargin(0));

        doc.Add(
            new Paragraph(
                "Telecom Sector Skill Council | Tel.: +91-124-4148029 | " +
                "tssc@tsscindia.com | www.tsscindia.com")
                .SetFontSize(8)
                .SetFontColor(muted)
                .SetTextAlignment(TextAlignment.CENTER)
                .SetMargin(0)
                .SetMarginTop(8));

        doc.Close();

        return ms.ToArray();
    }
    // Indian numbering: crore / lakh / thousand
    static string AmountInWords(decimal amount)
    {
        long rupees = (long)Math.Floor(amount);
        int paise = (int)Math.Round((amount - rupees) * 100);

        string[] ones = { "", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten",
            "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen" };
        string[] tens = { "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety" };

        string Below100(int n) => n < 20 ? ones[n] : tens[n / 10] + (n % 10 > 0 ? " " + ones[n % 10] : "");
        string Below1000(int n) => n >= 100
            ? ones[n / 100] + " Hundred" + (n % 100 > 0 ? " " + Below100(n % 100) : "")
            : Below100(n);

        string Convert(long n)
        {
            if (n == 0) return "Zero";
            var parts = new List<string>();
            if (n >= 10000000) { parts.Add(Below1000((int)(n / 10000000)) + " Crore"); n %= 10000000; }
            if (n >= 100000) { parts.Add(Below100((int)(n / 100000)) + " Lakh"); n %= 100000; }
            if (n >= 1000) { parts.Add(Below100((int)(n / 1000)) + " Thousand"); n %= 1000; }
            if (n > 0) { parts.Add(Below1000((int)n)); }
            return string.Join(" ", parts);
        }

        var text = "Rupees " + Convert(rupees);
        if (paise > 0) text += " and " + Convert(paise) + " Paise";
        return text + " Only";
    }
}