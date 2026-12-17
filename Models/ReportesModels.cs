namespace TecnologiaDigitalLK.Models;

public class CierreDiarioReporteDto
{
    public DateTime FechaConsultada { get; set; }
    public int SucursalId { get; set; }
    public string SucursalNombre { get; set; } = string.Empty;
    public int CantidadVentas { get; set; }
    public decimal TotalIngresos { get; set; }
    public int CantidadGastos { get; set; }
    public decimal TotalGastos { get; set; }
    public decimal IngresosEnEfectivo { get; set; }
    public decimal EfectivoEsperadoEnCaja { get; set; }
    public List<DesgloseMetodoPagoDto> DesgloseIngresosPorMetodoPago { get; set; } = new();
}

public class DesgloseMetodoPagoDto
{
    public int MetodoPagoId { get; set; }
    public string MetodoPagoNombre { get; set; } = string.Empty;
    public decimal TotalIngresos { get; set; }
}

public class AlertasSucursalResponseDto
{
    public int SucursalId { get; set; }
    public int DiasEvaluadosBajaRotacion { get; set; }
    public int TotalStockCritico { get; set; }
    public int TotalBajaRotacion { get; set; }
    public List<StockCriticoItemDto> StockCritico { get; set; } = new();
    public List<BajaRotacionItemDto> BajaRotacion { get; set; } = new();
}

public class StockCriticoItemDto
{
    public int ProductoId { get; set; }
    public string ProductoNombre { get; set; } = string.Empty;
    public string CategoriaNombre { get; set; } = string.Empty;
    public int CantidadActual { get; set; }
    public int StockMinimo { get; set; }
    public int UnidadesFaltantes { get; set; }
}

public class BajaRotacionItemDto
{
    public int ProductoId { get; set; }
    public string ProductoNombre { get; set; } = string.Empty;
    public string CategoriaNombre { get; set; } = string.Empty;
    public int CantidadActual { get; set; }
    public decimal CapitalInmovilizado { get; set; }
    public DateTime? UltimaFechaVenta { get; set; }
    public int? DiasSinVender { get; set; } // <-- Agregado el '?'
}