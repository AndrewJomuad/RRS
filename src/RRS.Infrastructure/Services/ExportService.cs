using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using RRS.Domain;
using RRS.Domain.Entities;

namespace RRS.Infrastructure.Services;

public interface IExportService
{
    byte[] ReceiptPdf(Reservation r, HotelSettings s);
    byte[] ReportPdf(string title, string subtitle, IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string>> rows, IReadOnlyList<(string Label, string Value)> summary);
    byte[] ReportExcel(string title, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows);
    byte[] Csv(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows);
}

public class ExportService : IExportService
{
    private static readonly string Accent = "#0F3D3E";
    private static readonly string Muted = "#6B7280";

    static ExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] ReceiptPdf(Reservation r, HotelSettings s)
    {
        var doc = Document.Create(c =>
        {
            c.Page(p =>
            {
                p.Size(PageSizes.A4);
                p.Margin(36);
                p.DefaultTextStyle(t => t.FontSize(9).FontColor("#111827"));

                p.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(x =>
                        {
                            x.Item().Text(s.HotelName).FontSize(18).Bold().FontColor(Accent);
                            x.Item().Text(s.HotelAddress).FontSize(8).FontColor(Muted);
                            x.Item().Text($"{s.HotelPhone}  ·  {s.HotelEmail}").FontSize(8).FontColor(Muted);
                        });
                        row.ConstantItem(150).AlignRight().Column(x =>
                        {
                            x.Item().Text("PAYMENT RECEIPT").FontSize(11).Bold().FontColor(Accent);
                            x.Item().Text(r.ConfirmationNumber).FontSize(9).FontColor(Muted);
                            x.Item().Text(DateTime.UtcNow.ToString("dd MMM yyyy HH:mm") + " UTC").FontSize(8).FontColor(Muted);
                        });
                    });
                    col.Item().PaddingTop(8).BorderBottom(1).BorderColor("#D1D5DB");
                });

                p.Content().PaddingVertical(14).Column(col =>
                {
                    col.Spacing(10);

                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(x =>
                        {
                            x.Item().Text("GUEST").FontSize(7).Bold().FontColor(Muted);
                            x.Item().Text($"{r.GuestFirstName} {r.GuestLastName}").Bold();
                            x.Item().Text(r.GuestEmail).FontSize(8);
                            x.Item().Text(r.GuestPhone).FontSize(8);
                        });
                        row.RelativeItem().Column(x =>
                        {
                            x.Item().Text("STAY").FontSize(7).Bold().FontColor(Muted);
                            x.Item().Text($"{r.CheckInDate:dd MMM yyyy} → {r.CheckOutDate:dd MMM yyyy}");
                            x.Item().Text($"{r.Nights} night(s) · {r.Adults} adult(s), {r.Children} child(ren)").FontSize(8);
                            x.Item().Text($"Room: {r.AssignedRoom?.RoomNumber ?? "To be assigned"}").FontSize(8);
                        });
                        row.RelativeItem().Column(x =>
                        {
                            x.Item().Text("STATUS").FontSize(7).Bold().FontColor(Muted);
                            x.Item().Text(r.Status.ToString());
                            x.Item().Text(r.PaymentStatus.ToString()).FontSize(8);
                            x.Item().Text($"Booked via {r.BookingSource}").FontSize(8);
                        });
                    });

                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(cd =>
                        {
                            cd.RelativeColumn(3);
                            cd.RelativeColumn(1);
                            cd.RelativeColumn(1);
                            cd.RelativeColumn(1);
                        });

                        t.Header(h =>
                        {
                            foreach (var label in new[] { "Description", "Nights", "Rate", "Amount" })
                            {
                                h.Cell().Background(Accent).Padding(5)
                                    .Text(label).FontColor("#FFFFFF").FontSize(8).Bold();
                            }
                        });

                        var i = 0;
                        foreach (var n in r.RateSnapshots.OrderBy(x => x.Night))
                        {
                            var bg = i++ % 2 == 0 ? "#FFFFFF" : "#F9FAFB";
                            t.Cell().Background(bg).Padding(5).Text($"{n.Night:dd MMM yyyy} — {r.RoomType?.Name} ({n.RateSource})").FontSize(8);
                            t.Cell().Background(bg).Padding(5).Text("1").FontSize(8);
                            t.Cell().Background(bg).Padding(5).Text(n.NightlyRate.ToString("N2")).FontSize(8);
                            t.Cell().Background(bg).Padding(5).AlignRight().Text(n.NightlyRate.ToString("N2")).FontSize(8);
                        }
                    });

                    col.Item().AlignRight().Width(240).Column(x =>
                    {
                        x.Spacing(3);
                        void Line(string label, string value, bool bold = false, string? color = null)
                        {
                            x.Item().Row(row =>
                            {
                                row.RelativeItem().Text(label).FontSize(8).FontColor(Muted);
                                var span = row.ConstantItem(90).AlignRight().Text(value).FontSize(8)
                                    .FontColor(color ?? "#111827");
                                if (bold) span.Bold();
                            });
                        }
                        Line("Room subtotal", r.RoomSubtotal.ToString("N2"));
                        Line($"Tax ({r.TaxRateSnapshot:0.##}%)", r.TaxAmount.ToString("N2"));
                        Line($"Service charge ({r.ServiceChargeRateSnapshot:0.##}%)", r.ServiceChargeAmount.ToString("N2"));
                        Line("Total", r.TotalAmount.ToString("N2"), true);
                        Line("Paid", r.AmountPaid.ToString("N2"));
                        Line("Refunded", r.RefundedAmount.ToString("N2"));
                        Line("Balance due", r.OutstandingBalance.ToString("N2"), true,
                            r.OutstandingBalance > 0 ? "#B91C1C" : "#047857");
                    });

                    if (r.Payments.Count > 0)
                    {
                        col.Item().PaddingTop(6).Text("PAYMENTS").FontSize(7).Bold().FontColor(Muted);
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(cd =>
                            {
                                cd.RelativeColumn(2); cd.RelativeColumn(2); cd.RelativeColumn(2);
                                cd.RelativeColumn(1); cd.RelativeColumn(1);
                            });
                            t.Header(h =>
                            {
                                foreach (var label in new[] { "Reference", "Date (UTC)", "Method", "Status", "Amount" })
                                    h.Cell().Background("#E5E7EB").Padding(4).Text(label).FontSize(7).Bold();
                            });
                            foreach (var p in r.Payments.OrderBy(x => x.CreatedUtc))
                            {
                                t.Cell().Padding(4).Text(p.PaymentReference).FontSize(7);
                                t.Cell().Padding(4).Text(p.CreatedUtc.ToString("dd MMM yyyy HH:mm")).FontSize(7);
                                t.Cell().Padding(4).Text(p.Method.ToString()).FontSize(7);
                                t.Cell().Padding(4).Text(p.Status.ToString()).FontSize(7);
                                t.Cell().Padding(4).AlignRight().Text(p.Amount.ToString("N2")).FontSize(7);
                            }
                        });
                    }

                    col.Item().PaddingTop(8).Text(r.CancellationPolicySnapshot).FontSize(7).FontColor(Muted);
                });

                p.Footer().Column(col =>
                {
                    col.Item().BorderBottom(1).BorderColor("#D1D5DB");
                    col.Item().PaddingTop(4).Row(row =>
                    {
                        row.RelativeItem().Text($"Thank you for staying with {s.HotelName}.").FontSize(7).FontColor(Muted);
                        row.ConstantItem(120).AlignRight().Text(t =>
                        {
                            t.Span("Page ").FontSize(7).FontColor(Muted);
                            t.CurrentPageNumber().FontSize(7).FontColor(Muted);
                            t.Span(" of ").FontSize(7).FontColor(Muted);
                            t.TotalPages().FontSize(7).FontColor(Muted);
                        });
                    });
                });
            });
        });

        return doc.GeneratePdf();
    }

    public byte[] ReportPdf(string title, string subtitle, IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string>> rows, IReadOnlyList<(string Label, string Value)> summary)
    {
        var doc = Document.Create(c =>
        {
            c.Page(p =>
            {
                p.Size(PageSizes.A4.Landscape());
                p.Margin(28);
                p.DefaultTextStyle(t => t.FontSize(8).FontColor("#111827"));

                p.Header().Column(col =>
                {
                    col.Item().Text(title).FontSize(15).Bold().FontColor(Accent);
                    col.Item().Text(subtitle).FontSize(8).FontColor(Muted);
                    col.Item().PaddingTop(6).BorderBottom(1).BorderColor("#D1D5DB");
                });

                p.Content().PaddingVertical(10).Column(col =>
                {
                    if (summary.Count > 0)
                    {
                        col.Item().PaddingBottom(8).Row(row =>
                        {
                            foreach (var (label, value) in summary)
                            {
                                row.RelativeItem().Column(x =>
                                {
                                    x.Item().Text(label.ToUpperInvariant()).FontSize(6).Bold().FontColor(Muted);
                                    x.Item().Text(value).FontSize(10).Bold().FontColor(Accent);
                                });
                            }
                        });
                    }

                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(cd =>
                        {
                            foreach (var _ in headers) cd.RelativeColumn();
                        });

                        t.Header(h =>
                        {
                            foreach (var label in headers)
                                h.Cell().Background(Accent).Padding(4).Text(label).FontColor("#FFFFFF").FontSize(7).Bold();
                        });

                        var i = 0;
                        foreach (var row in rows)
                        {
                            var bg = i++ % 2 == 0 ? "#FFFFFF" : "#F9FAFB";
                            foreach (var cell in row)
                                t.Cell().Background(bg).Padding(4).Text(cell).FontSize(7);
                        }
                    });

                    if (rows.Count == 0)
                        col.Item().PaddingTop(12).Text("No records matched the selected filters.").FontColor(Muted);
                });

                p.Footer().Row(row =>
                {
                    row.RelativeItem().Text($"Generated {DateTime.UtcNow:dd MMM yyyy HH:mm} UTC").FontSize(7).FontColor(Muted);
                    row.ConstantItem(100).AlignRight().Text(t =>
                    {
                        t.CurrentPageNumber().FontSize(7).FontColor(Muted);
                        t.Span(" / ").FontSize(7).FontColor(Muted);
                        t.TotalPages().FontSize(7).FontColor(Muted);
                    });
                });
            });
        });

        return doc.GeneratePdf();
    }

    public byte[] ReportExcel(string title, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(SafeSheetName(title));

        ws.Cell(1, 1).Value = title;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Range(1, 1, 1, Math.Max(1, headers.Count)).Merge();

        for (var i = 0; i < headers.Count; i++)
        {
            var cell = ws.Cell(3, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml(Accent);
            cell.Style.Font.FontColor = XLColor.White;
        }

        for (var r = 0; r < rows.Count; r++)
        {
            for (var c = 0; c < rows[r].Count; c++)
            {
                var cell = ws.Cell(4 + r, c + 1);
                var text = rows[r][c];
                if (decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var num))
                    cell.Value = num;
                else
                    cell.Value = text;
            }
        }

        ws.SheetView.FreezeRows(3);
        ws.Range(3, 1, 3 + rows.Count, Math.Max(1, headers.Count)).SetAutoFilter();
        ws.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public byte[] Csv(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var sb = new StringBuilder();
        sb.Append('\uFEFF'); // UTF-8 BOM so Excel opens it correctly
        sb.AppendLine(string.Join(",", headers.Select(Escape)));

        foreach (var row in rows)
            sb.AppendLine(string.Join(",", row.Select(Escape)));

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private static string Escape(string value)
    {
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }

    private static string SafeSheetName(string name)
    {
        var invalid = new[] { ':', '\\', '/', '?', '*', '[', ']' };
        var clean = new string(name.Where(ch => !invalid.Contains(ch)).ToArray());
        return clean.Length > 31 ? clean[..31] : (clean.Length == 0 ? "Report" : clean);
    }
}
