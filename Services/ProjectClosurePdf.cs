using iText.IO.Font.Constants;
using iText.IO.Image;
using iText.Kernel.Colors;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Layout;
using iText.Layout.Borders;
using iText.Layout.Element;
using iText.Layout.Properties;
using System.Globalization;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Services
{
    // Donor / management report for a closed CSR project, in the TSSC logo colours
    // (orange figure, crimson wordmark, Skill India navy). Light header: logo left, title right, thin rule.
    public static class ProjectClosurePdf
    {
        private static readonly CultureInfo Inr = CultureInfo.GetCultureInfo("en-IN");

        private static readonly DeviceRgb Orange = new(232, 115, 26);     // TSSC figure
        private static readonly DeviceRgb Crimson = new(163, 48, 76);     // TSSC wordmark
        private static readonly DeviceRgb Navy = new(40, 40, 90);         // Skill India
        private static readonly DeviceRgb Tint = new(255, 246, 238);      // warm light tint
        private static readonly DeviceRgb Grey = new(110, 120, 140);
        private static readonly DeviceRgb Line = new(235, 225, 215);
        private static readonly DeviceRgb Green = new(34, 139, 90);
        private static readonly DeviceRgb Red = new(200, 40, 50);

        // logo: optional PNG/JPG bytes (e.g. wwwroot/images/tssc-logo.png)
        public static byte[] Build(CsrProjectClosureVM m, byte[]? logo = null)
        {
            using var ms = new MemoryStream();
            using (var pdf = new PdfDocument(new PdfWriter(ms)))
            using (var doc = new Document(pdf, PageSize.A4))
            {
                doc.SetMargins(36, 36, 48, 36);
                var bold = PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD);
                var reg = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                doc.SetFont(reg).SetFontSize(10).SetFontColor(Navy);

                Header(doc, bold, reg, m, logo);

                // 1. target vs achievement
                Heading(doc, bold, "Target vs achievement");
                var kpi = new Table(UnitValue.CreatePercentArray(5)).UseAllAvailableWidth().SetMarginBottom(6);
                Kpi(kpi, bold, m.Target.ToString(), "Target", Navy);
                Kpi(kpi, bold, m.BatchCount.ToString(), "Batches", Navy);
                Kpi(kpi, bold, m.Enrolled.ToString(), $"Enrolled ({m.EnrolledPercent:0.#}%)", Navy);
                Kpi(kpi, bold, m.Passed.ToString(), $"Passed ({m.PassRate:0.#}%)", Navy);
                Kpi(kpi, bold, m.Certified.ToString(), $"Certified ({m.AchievedPercent:0.#}%)", Green);
                doc.Add(kpi);
                Bar(doc, reg, "Enrolled vs target", m.EnrolledPercent, Orange);
                Bar(doc, reg, "Certified vs target", m.AchievedPercent, Crimson);

                // 2. financial summary
                Heading(doc, bold, "Financial summary (INR)");
                var fin = new Table(UnitValue.CreatePercentArray(new float[] { 70, 30 })).UseAllAvailableWidth();
                FinRow(fin, reg, bold, "Approved budget", m.Budget, true, false, null);
                FinRow(fin, reg, bold, "Training", m.UtilTraining, false, false, null);
                FinRow(fin, reg, bold, "Assessment", m.UtilAssessment, false, false, null);
                FinRow(fin, reg, bold, "Certification", m.UtilCertification, false, false, null);
                FinRow(fin, reg, bold, "Other", m.UtilOther, false, false, null);
                FinRow(fin, reg, bold, $"Total utilised ({m.UtilisedPercent:0.#}% of budget)", m.Utilised, true, true, null);
                FinRow(fin, reg, bold, "Balance", m.Balance, true, true, m.Balance < 0 ? Red : Green);
                doc.Add(fin);
                if (!string.IsNullOrWhiteSpace(m.FinanceRemarks))
                    doc.Add(new Paragraph("Finance remarks: " + m.FinanceRemarks).SetFontColor(Grey).SetFontSize(9).SetMarginTop(4));

                // 3. batches
                Heading(doc, bold, "Batch summary");
                var bt = new Table(UnitValue.CreatePercentArray(new float[] { 15, 25, 22, 9.5f, 9.5f, 9.5f, 9.5f })).UseAllAvailableWidth();
                foreach (var h in new[] { "Batch", "Training partner", "Job role", "Enrolled", "Assessed", "Passed", "Certified" })
                    bt.AddHeaderCell(new Cell().Add(new Paragraph(h).SetFont(bold).SetFontSize(9).SetFontColor(ColorConstants.WHITE))
                        .SetBackgroundColor(Navy).SetBorder(Border.NO_BORDER).SetPadding(5));
                int i = 0;
                foreach (var b in m.Batches)
                {
                    var bg = i++ % 2 == 0 ? (Color)ColorConstants.WHITE : Tint;
                    var vals = new[] { b.BatchCode, b.TpName ?? "", b.JobRoleName ?? "", b.Enrolled.ToString(), b.Assessed.ToString(), b.Passed.ToString(), b.Certified.ToString() };
                    for (int k = 0; k < vals.Length; k++)
                        bt.AddCell(new Cell().Add(new Paragraph(vals[k]).SetFontSize(9)).SetBackgroundColor(bg)
                            .SetBorder(Border.NO_BORDER).SetBorderBottom(new SolidBorder(Line, 0.5f)).SetPadding(5)
                            .SetTextAlignment(k >= 3 ? TextAlignment.CENTER : TextAlignment.LEFT));
                }
                doc.Add(bt);

                // 4 + 5
                Heading(doc, bold, "Impact assessment");
                doc.Add(TextBox(m.ImpactNotes));
                Heading(doc, bold, "Closing remarks");
                doc.Add(TextBox(m.ClosingRemarks));

                // footer on every page
                int n = pdf.GetNumberOfPages();
                for (int p = 1; p <= n; p++)
                {
                    var rect = pdf.GetPage(p).GetPageSize();
                    var pc = new iText.Kernel.Pdf.Canvas.PdfCanvas(pdf.GetPage(p));
                    pc.SetStrokeColor(Orange).SetLineWidth(1.2f).MoveTo(36, 40).LineTo(rect.GetWidth() - 36, 40).Stroke();
                    doc.ShowTextAligned(new Paragraph("Telecom Sector Skill Council").SetFontSize(8).SetFontColor(Grey),
                        36, 28, p, TextAlignment.LEFT, VerticalAlignment.BOTTOM, 0);
                    doc.ShowTextAligned(new Paragraph($"Page {p} of {n}").SetFontSize(8).SetFontColor(Grey),
                        rect.GetWidth() - 36, 28, p, TextAlignment.RIGHT, VerticalAlignment.BOTTOM, 0);
                }
            }
            return ms.ToArray();
        }

        // ---------- light header: logo left, title right, thin crimson rule + orange stripe ----------
        private static void Header(Document doc, PdfFont bold, PdfFont reg, CsrProjectClosureVM m, byte[]? logo)
        {
            var t = new Table(UnitValue.CreatePercentArray(new float[] { 42, 58 })).UseAllAvailableWidth();

            var left = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetVerticalAlignment(VerticalAlignment.MIDDLE);
            if (logo != null)
            {
                try
                {
                    var data = ImageDataFactory.Create(logo);
                    float pw = data.GetWidth(), ph = data.GetHeight();     // pixels

                    const float targetH = 50f;                              // display height in points (about 18 mm) - change to taste
                    float h = Math.Min(targetH, ph);                        // never upscale beyond the original
                    float w = pw * h / ph;                                  // width from the same ratio

                    left.Add(new Image(data).ScaleAbsolute(w, h));
                }
                catch
                {
                    left.Add(Wordmark(bold, reg));
                }
            }
            else left.Add(Wordmark(bold, reg));
            t.AddCell(left);

            var right = new Cell().SetBorder(Border.NO_BORDER).SetPadding(0).SetTextAlignment(TextAlignment.RIGHT).SetVerticalAlignment(VerticalAlignment.MIDDLE);
            right.Add(new Paragraph("CSR Project Closure Report").SetFont(bold).SetFontSize(17).SetFontColor(Crimson).SetMarginBottom(2));
            right.Add(new Paragraph(m.ProjectName).SetFont(bold).SetFontSize(11).SetFontColor(Navy).SetMarginBottom(1));
            right.Add(new Paragraph(
    $"Closed on {m.ClosedOn?.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}   |   Generated {DateTime.Now.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}")
    .SetFontSize(8.5f).SetFontColor(Grey).SetMarginBottom(0));

            t.AddCell(right);
            doc.Add(t);

            var rule = new Table(UnitValue.CreatePercentArray(new float[] { 88, 12 })).UseAllAvailableWidth().SetMarginTop(10);
            rule.AddCell(new Cell().SetHeight(2).SetBackgroundColor(Crimson).SetBorder(Border.NO_BORDER).SetPadding(0));
            rule.AddCell(new Cell().SetHeight(2).SetBackgroundColor(Orange).SetBorder(Border.NO_BORDER).SetPadding(0));
            doc.Add(rule);
        }

        private static Paragraph Wordmark(PdfFont bold, PdfFont reg)
        {
            var p = new Paragraph().SetMargin(0);
            p.Add(new Text("TSSC").SetFont(bold).SetFontSize(24).SetFontColor(Orange));
            //p.Add(new Text("  ONE").SetFont(reg).SetFontSize(24).SetFontColor(Crimson));
            return p;
        }

        // ---------- pieces (original design) ----------
        private static void Heading(Document doc, PdfFont bold, string text)
        {
            doc.Add(new Paragraph(text).SetFont(bold).SetFontSize(12).SetFontColor(Crimson)
                .SetBorderLeft(new SolidBorder(Orange, 3)).SetPaddingLeft(8).SetMarginTop(14).SetMarginBottom(6).SetKeepWithNext(true));
        }

        private static void Kpi(Table t, PdfFont bold, string value, string label, Color valueColor)
        {
            var c = new Cell().SetBackgroundColor(Tint).SetBorder(new SolidBorder(ColorConstants.WHITE, 3)).SetPadding(8).SetTextAlignment(TextAlignment.CENTER);
            c.Add(new Paragraph(value).SetFont(bold).SetFontSize(20).SetFontColor(valueColor).SetMarginBottom(0));
            c.Add(new Paragraph(label).SetFontSize(8).SetFontColor(Grey).SetMarginTop(0));
            t.AddCell(c);
        }

        private static void Bar(Document doc, PdfFont reg, string label, decimal pct, Color fill)
        {
            var p = (float)Math.Max(0, Math.Min(100, pct));
            doc.Add(new Paragraph($"{label}: {pct:0.#}%").SetFont(reg).SetFontSize(8.5f).SetFontColor(Grey).SetMarginTop(4).SetMarginBottom(2));
            Table bar;
            if (p <= 0.5f) { bar = new Table(1).UseAllAvailableWidth(); bar.AddCell(BarCell(Line)); }
            else if (p >= 99.5f) { bar = new Table(1).UseAllAvailableWidth(); bar.AddCell(BarCell(fill)); }
            else { bar = new Table(UnitValue.CreatePercentArray(new[] { p, 100 - p })).UseAllAvailableWidth(); bar.AddCell(BarCell(fill)); bar.AddCell(BarCell(Line)); }
            doc.Add(bar);
        }

        private static Cell BarCell(Color c) => new Cell().SetHeight(7).SetBackgroundColor(c).SetBorder(Border.NO_BORDER).SetPadding(0);

        private static void FinRow(Table t, PdfFont reg, PdfFont bold, string label, decimal v, bool strong, bool topLine, Color? colour)
        {
            var font = strong ? bold : reg;
            var a = new Cell().Add(new Paragraph(label).SetFont(font).SetFontSize(10)).SetBorder(Border.NO_BORDER)
                .SetBorderBottom(new SolidBorder(Line, 0.5f)).SetPadding(6).SetBackgroundColor(strong ? Tint : ColorConstants.WHITE);
            var b = new Cell().Add(new Paragraph(v.ToString("N2", Inr)).SetFont(font).SetFontSize(10).SetFontColor(colour ?? Navy))
                .SetBorder(Border.NO_BORDER).SetBorderBottom(new SolidBorder(Line, 0.5f)).SetPadding(6)
                .SetTextAlignment(TextAlignment.RIGHT).SetBackgroundColor(strong ? Tint : ColorConstants.WHITE);
            if (topLine) { a.SetBorderTop(new SolidBorder(Orange, 1.2f)); b.SetBorderTop(new SolidBorder(Orange, 1.2f)); }
            t.AddCell(a); t.AddCell(b);
        }

        private static Div TextBox(string? text)
        {
            var d = new Div().SetBackgroundColor(Tint).SetBorderLeft(new SolidBorder(Orange, 3)).SetPadding(10);
            d.Add(new Paragraph(string.IsNullOrWhiteSpace(text) ? "-" : text).SetFontSize(10).SetMultipliedLeading(1.25f));
            return d;
        }
    }
}