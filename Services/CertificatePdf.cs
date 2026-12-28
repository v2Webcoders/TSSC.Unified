using iText.Barcodes;
using iText.IO.Font.Constants;
using iText.IO.Image;
using iText.Kernel.Colors;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using System.Globalization;

namespace TSSC.Unified.Services
{
    // Draws one certificate (A4 landscape) with iText and returns the PDF bytes.
    // The background picture carries only the logos, signature and a faint pattern.
    // Frame, heading, text, signature line and QR code are vector drawings, so they stay sharp when printed.
    // Uses the standard PDF fonts (Helvetica / Times), as in the existing membership certificate.
    // All positions are PDF points, origin bottom-left (page 842 x 595).
    public static class CertificatePdf
    {
        private static readonly DeviceRgb Gold = new(201, 162, 75);
        private static readonly DeviceRgb Blue = new(31, 78, 160);
        private static readonly DeviceRgb Navy = new(16, 52, 128);
        private static readonly DeviceRgb Gray = new(60, 66, 80);
        private static readonly DeviceRgb Ink = new(25, 25, 35);

        public static byte[] Create(string templatePath, CertificateOptions o,
            string name, string course, DateTime date, string number, string verifyUrl)
        {
            using var ms = new MemoryStream();
            var pageSize = PageSize.A4.Rotate();
            float W = pageSize.GetWidth(), H = pageSize.GetHeight();

            var writer = new PdfWriter(ms);
            var pdf = new PdfDocument(writer);
            pdf.GetDocumentInfo().SetTitle("Certificate " + number);
            pdf.GetDocumentInfo().SetAuthor("Telecom Sector Skill Council");
            var page = pdf.AddNewPage(pageSize);
            var canvas = new PdfCanvas(page);

            PdfFont helv = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
            PdfFont helvBold = PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD);
            PdfFont times = PdfFontFactory.CreateFont(StandardFonts.TIMES_ROMAN);
            PdfFont timesBold = PdfFontFactory.CreateFont(StandardFonts.TIMES_BOLD);
            PdfFont timesItalic = PdfFontFactory.CreateFont(StandardFonts.TIMES_ITALIC);

            // ---------- background picture ----------
            var bg = ImageDataFactory.Create(templatePath);
            canvas.AddImageFittedIntoRectangle(bg, new Rectangle(0, 0, W, H), false);

            // ---------- frame: thick gold line + thin inner line ----------
            canvas.SetStrokeColor(Gold).SetLineWidth(6).Rectangle(10, 10, W - 20, H - 20).Stroke();
            canvas.SetStrokeColor(Gold).SetLineWidth(1).Rectangle(22, 22, W - 44, H - 44).Stroke();

            // ---------- helpers ----------
            float Width(string s, PdfFont f, float size, float spacing = 0) =>
                f.GetWidth(s, size) + spacing * Math.Max(0, s.Length - 1);

            void Draw(string s, float x, float y, PdfFont f, float size, Color color, float spacing = 0)
            {
                canvas.BeginText().SetFontAndSize(f, size).SetFillColor(color).SetCharacterSpacing(spacing)
                      .MoveText(x, y).ShowText(s).EndText();
            }

            void Center(string s, float y, PdfFont f, float size, Color color, float cx = -1, float spacing = 0)
            {
                if (cx < 0) cx = W / 2;
                Draw(s, cx - Width(s, f, size, spacing) / 2, y, f, size, color, spacing);
            }

            float Fit(string s, PdfFont f, float size, float maxWidth)   // long text shrinks to fit
            {
                while (Width(s, f, size) > maxWidth && size > 10) size -= 0.5f;
                return size;
            }

            // ---------- heading: CERTIFICATE  of  COMPLETION ----------
            const float hSize = 32, ofSize = 38, hSpace = 2f, gap = 16, hy = 420;
            float w1 = Width("CERTIFICATE", helvBold, hSize, hSpace);
            float w2 = Width("of", timesItalic, ofSize);
            float w3 = Width("COMPLETION", helvBold, hSize, hSpace);
            float hx = W / 2 - (w1 + gap + w2 + gap + w3) / 2;
            Draw("CERTIFICATE", hx, hy, helvBold, hSize, Blue, hSpace);
            Draw("of", hx + w1 + gap, hy, timesItalic, ofSize, Gold);
            Draw("COMPLETION", hx + w1 + gap + w2 + gap, hy, helvBold, hSize, Blue, hSpace);
            canvas.SetStrokeColor(Gold).SetLineWidth(1.2f).MoveTo(W / 2 - 60, 404).LineTo(W / 2 + 60, 404).Stroke();

            // ---------- body ----------
            Center("This is to certify that", 372, times, 15, Gray);

            float nameSize = Fit(name, helvBold, 32, 560);
            Center(name, 322, helvBold, nameSize, Navy);
            float underline = Math.Max(Width(name, helvBold, nameSize) + 40, 300);
            canvas.SetStrokeColor(Gold).SetLineWidth(1).MoveTo(W / 2 - underline / 2, 311).LineTo(W / 2 + underline / 2, 311).Stroke();

            Center(o.CompletionText, 280, times, 15, Gray);

            float courseSize = Fit(course, helvBold, 22, 620);
            Center(course, 238, helvBold, courseSize, Ink);

            const string p1 = "offered by the ", p2 = "Telecom Sector Skill Council";
            float ow = Width(p1, times, 15) + Width(p2, timesBold, 15);
            float ox = W / 2 - ow / 2;
            Draw(p1, ox, 198, times, 15, Gray);
            Draw(p2, ox + Width(p1, times, 15), 198, timesBold, 15, Ink);

            Center("Date: " + date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture), 160, times, 14, Ink);

            // ---------- signature block (the signature picture is part of the background) ----------
            canvas.SetStrokeColor(Ink).SetLineWidth(0.8f).MoveTo(W / 2 - 85, 75).LineTo(W / 2 + 85, 75).Stroke();
            Center(o.SignatoryName, 60, times, 13, Ink);
            Center(o.SignatoryTitle, 45, times, 12, Gray);

            // ---------- certificate number (bottom left) ----------
            const string label = "Certificate No.: ";
            Draw(label, 52, 58, helv, 10, Gray);
            Draw(number, 52 + Width(label, helv, 10), 58, helvBold, 10, Ink);

            // ---------- QR code (bottom right) on a white backing ----------
            canvas.SetFillColor(ColorConstants.WHITE).Rectangle(702, 54, 108, 108).Fill();
            var qr = new BarcodeQRCode(verifyUrl);
            var qrForm = qr.CreateFormXObject(ColorConstants.BLACK, pdf);
            canvas.AddXObjectFittedIntoRectangle(qrForm, new Rectangle(714, 66, 84, 84));
            Center("Scan to verify", 40, helv, 7.5f, Gray, 756);

            pdf.Close();
            return ms.ToArray();
        }
    }
}
