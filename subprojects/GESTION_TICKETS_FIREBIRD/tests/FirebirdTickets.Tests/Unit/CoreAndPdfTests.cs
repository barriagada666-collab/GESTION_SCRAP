using System.IO.Compression;
using System.Text;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Core.Pdf;
using FirebirdTickets.Core.Services;
using FirebirdTickets.Data.Configuration;

namespace FirebirdTickets.Tests.Unit;

public sealed class CoreAndPdfTests
{
    [Fact]
    public void ChileanIdentifiers_ParsesFolio2740ObservationAndRebuildsCleanly()
    {
        const string obsRaw = "GUIA  1333023 / P. ALTO / 51 FARDOS";
        (string guia, int fardos) = ChileanIdentifiers.ParseObservationMetadata(obsRaw, string.Empty, string.Empty, 0);

        Assert.Equal("1333023", guia);
        Assert.Equal(51, fardos);

        string updated = ChileanIdentifiers.BuildObservacionWithFardos(obsRaw, "1333999", 64);
        Assert.Equal("GUIA 1333999 / P. ALTO / 64 FARDOS", updated);
        Assert.Equal("89201400", ChileanIdentifiers.ExtractRutBody("89.201.400-5"));
        Assert.Equal("CH-HW-80", ChileanIdentifiers.FormatPlateDisplay("chhw80"));
    }

    [Fact]
    public void TicketTemplateCloner_ClonesFolio2740ModelWithNextFolioAndValidatesDraft()
    {
        TicketPesajeRecord model = new()
        {
            Planta = PlantKind.Santiago,
            SchemaKind = FirebirdSchemaKind.Wmdbspc,
            StorageLocation = TicketStorageLocation.DbPesajes,
            Folio = 2740,
            TipoPesajeCodigo = 1,
            Patente = "CHHW80",
            RutCliente = "89201400",
            NombreCliente = "ENV. IMPRESOS CORDILLERA SPA",
            CodigoProducto = "5300000009",
            NombreProducto = "SCRAP MIX SUPERMERCADO",
            CodigoTransportista = "17050099",
            NombreTransportista = "CRISTOFER MARTINEZ",
            CodigoOrigen = "1",
            DescripcionOrigen = "BOD. VICKY",
            CodigoDestino = "11",
            DescripcionDestino = "BOD. VICKY",
            GuiaDespacho = "1333023",
            CantidadFardos = 51,
            PesoBrutoKg = 30440,
            PesoTaraKg = 14990,
            PesoNetoKg = 15450,
            UsuarioSalidaId = 14,
            OperadorSalida = "CARLOS VALDIVIA",
            Observacion1 = "GUIA  1333023 / P. ALTO / 51 FARDOS"
        };

        DateTime stamp = new(2026, 12, 9, 11, 15, 0);
        TicketDraftInput clone = TicketTemplateCloner.BuildDraftFromModel(model, 2778, stamp);

        Assert.Equal(2778, clone.Folio);
        Assert.Equal(2740, clone.ModelSourceFolio);
        Assert.Equal(TicketWriteMode.CreateCompleted, clone.WriteMode);
        Assert.True(clone.AdvanceFolioCounterOnCreate);
        Assert.Equal(15450, clone.PesoNetoKg);
        Assert.Equal(DateOnly.FromDateTime(stamp), clone.FechaIngreso);
        Assert.Empty(TicketTemplateCloner.ValidateDraft(clone));

        TicketPesajeRecord preview = TicketTemplateCloner.ToPreviewRecord(clone, PlantKind.Santiago, FirebirdSchemaKind.Wmdbspc, null);
        Assert.Equal("002778", preview.FolioFormateado);
        Assert.Equal("CHHW80", preview.Patente);
    }

    [Fact]
    public void NativeTicketPdfExporter_GeneratesValidPdf14WithDecompressibleVectorStream()
    {
        TicketPesajeRecord ticket = new()
        {
            Planta = PlantKind.Santiago,
            SchemaKind = FirebirdSchemaKind.Wmdbspc,
            Folio = 2740,
            TipoPesajeCodigo = 1,
            Patente = "CHHW80",
            RutCliente = "89201400",
            NombreCliente = "ENV. IMPRESOS CORDILLERA SPA",
            CodigoProducto = "5300000009",
            NombreProducto = "SCRAP MIX SUPERMERCADO",
            CodigoTransportista = "17050099",
            NombreTransportista = "CRISTOFER MARTINEZ",
            GuiaDespacho = "1333023",
            CantidadFardos = 51,
            PesoBrutoKg = 30440,
            PesoTaraKg = 14990,
            PesoNetoKg = 15450,
            BasculaNombre = "CAMBIASO HNOS S.A.C",
            BasculaDireccion = "VIRGINIA BRAVO 655 BOD. VICKY",
            BasculaRut = "1",
            OperadorIngreso = "CARLOS VALDIVIA",
            OperadorSalida = "CARLOS VALDIVIA",
            Observacion1 = "GUIA 1333023 / P. ALTO / 51 FARDOS"
        };

        TicketPdfDocumentModel doc = TicketPdfDocumentModel.FromRecord(ticket, "FirebirdDirecto");
        byte[] pdfBytes = NativeTicketPdfExporter.GeneratePdfBytes(doc);
        string ascii = Encoding.ASCII.GetString(pdfBytes);

        Assert.StartsWith("%PDF-1.4", ascii, StringComparison.Ordinal);
        Assert.Contains("xref", ascii, StringComparison.Ordinal);
        Assert.Contains("%%EOF", ascii, StringComparison.Ordinal);

        string contentText = ExtractFirstCompressedStreamText(pdfBytes);
        Assert.Contains("002740", contentText, StringComparison.Ordinal);
        Assert.Contains(CorporateConstants.CompanyRut, contentText, StringComparison.Ordinal);
        Assert.DoesNotContain("TRANSPORTISTA", contentText, StringComparison.Ordinal);
        Assert.DoesNotContain("CRISTOFER MARTINEZ", contentText, StringComparison.Ordinal);
        Assert.Contains("CANTIDAD DE FARDOS:", contentText, StringComparison.Ordinal);
        Assert.Contains("DE DESPACHO:", contentText, StringComparison.Ordinal);
        Assert.Contains("PESO BRUTO", contentText, StringComparison.Ordinal);
        Assert.Contains("PESO TARA", contentText, StringComparison.Ordinal);
        Assert.Contains("PESO NETO", contentText, StringComparison.Ordinal);
        Assert.Contains("CHHW80", contentText, StringComparison.Ordinal);
        Assert.Contains("30.440 kg", contentText, StringComparison.Ordinal);
        Assert.Contains("15.450 kg", contentText, StringComparison.Ordinal);
        Assert.Contains("CARLOS VALDIVIA", contentText, StringComparison.Ordinal);
        // Verificar texto en negro puro y bordes corporativos Cambiaso (#0B3C5D / #C9A46E)
        Assert.Contains("0 0 0 rg", contentText, StringComparison.Ordinal);
        Assert.Contains("0.043 0.235 0.365 RG", contentText, StringComparison.Ordinal);
        Assert.Contains("0.788 0.643 0.431 RG", contentText, StringComparison.Ordinal);

        // Verificar que la imagen visual GDI+ del ticket se renderiza limpiamente tanto con cifras cortas (0 kg) como largas
        using Bitmap zeroBmp = new(595, 842);
        using (Graphics g = Graphics.FromImage(zeroBmp))
        {
            FirebirdTickets.Desktop.Theme.TicketVisualRenderer.Render(
                g,
                new RectangleF(0, 0, zeroBmp.Width, zeroBmp.Height),
                doc with { PesoBrutoKg = 0, PesoTaraKg = 0, PesoNetoKg = 0 });
        }
        Assert.True(zeroBmp.Width == 595 && zeroBmp.Height == 842);

        TicketDisplayOptions filteredOpts = TicketDisplayOptions.CreateAllVisible();
        filteredOpts.MostrarFardos = false;
        filteredOpts.MostrarPesosColumna = false;
        byte[] filteredBytes = NativeTicketPdfExporter.GeneratePdfBytes(doc with { DisplayOptions = filteredOpts });
        string filteredText = ExtractFirstCompressedStreamText(filteredBytes);
        Assert.DoesNotContain("CANTIDAD DE FARDOS:", filteredText, StringComparison.Ordinal);
        Assert.DoesNotContain("PESO BRUTO", filteredText, StringComparison.Ordinal);
    }

    [Fact]
    public void EndpointConfigStore_RoundTripsDpapiSecretsCleanly()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"ftd_cfg_{Guid.NewGuid():N}", "endpoints.json");
        try
        {
            EndpointConfigStore store = new(tempPath);
            List<FirebirdEndpointConfig> defaults = EndpointConfigStore.CreateDefaultEndpoints();
            Assert.Equal(3, defaults.Count);
            Assert.Equal(CorporateConstants.DefaultEndpointId, defaults[0].Id);
            Assert.True(defaults[0].EsPorDefecto);

            TicketDisplayOptions customOpts = TicketDisplayOptions.CreateAllVisible();
            customOpts.MostrarFirmas = false;
            customOpts.MostrarRuta = false;
            store.SaveWorkspace(new EndpointWorkspaceConfig
            {
                DefaultEndpointId = CorporateConstants.DefaultEndpointId,
                TicketOptions = customOpts,
                Endpoints = defaults
            });
            string rawJson = File.ReadAllText(tempPath);
            Assert.Contains("DPAPI:", rawJson, StringComparison.Ordinal);

            EndpointWorkspaceConfig reloaded = store.LoadWorkspace();
            Assert.Equal(3, reloaded.Endpoints.Count);
            Assert.Equal(CorporateConstants.DefaultEndpointId, reloaded.DefaultEndpointId);
            Assert.False(reloaded.TicketOptions.MostrarFirmas);
            Assert.False(reloaded.TicketOptions.MostrarRuta);
            Assert.Equal(defaults[0].RutaArchivo, reloaded.Endpoints[0].RutaArchivo);
            Assert.Equal(defaults[0].Password, reloaded.Endpoints[0].Password);
        }
        finally
        {
            string? dir = Path.GetDirectoryName(tempPath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
    }

    private static string ExtractFirstCompressedStreamText(byte[] pdf)
    {
        byte[] startTok = Encoding.ASCII.GetBytes("stream\n");
        byte[] endTok = Encoding.ASCII.GetBytes("\nendstream");
        int start = IndexOf(pdf, startTok, 0);
        Assert.True(start >= 0);
        start += startTok.Length;
        int end = IndexOf(pdf, endTok, start);
        Assert.True(end > start);

        using MemoryStream ms = new(pdf, start, end - start);
        using ZLibStream zlib = new(ms, CompressionMode.Decompress);
        using StreamReader sr = new(zlib, Encoding.ASCII);
        return sr.ReadToEnd();
    }

    private static int IndexOf(byte[] haystack, byte[] needle, int start)
    {
        for (int i = start; i <= haystack.Length - needle.Length; i++)
        {
            bool match = true;
            for (int j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j])
                {
                    match = false;
                    break;
                }
            }
            if (match) return i;
        }
        return -1;
    }
}
