namespace SiSCLOUD.Pos.Domain;

public enum UserRole
{
    Cajero = 0,
    Encargado = 1,
    Administrador = 2
}

public enum ProductKind
{
    Producto = 0,
    Servicio = 1,
    Insumo = 2,
    Receta = 3
}

public enum SaleUnit
{
    Unidad = 0,
    Kilogramo = 1
}

public enum SaleStatus
{
    Abierta = 0,
    EnEspera = 1,
    Cobrada = 2,
    Anulada = 3,
    Devuelta = 4
}

public enum PaymentKind
{
    Efectivo = 0,
    Debito = 1,
    Credito = 2,
    Transferencia = 3,
    Qr = 4,
    CuentaCorriente = 5
}

public enum CashMovementKind
{
    Ingreso = 0,
    Egreso = 1
}

public enum TableState
{
    Libre = 0,
    Ocupada = 1,
    PidioCuenta = 2
}

public enum LedgerKind
{
    Debito = 0,
    Credito = 1
}

public enum VatCondition
{
    ConsumidorFinal = 0,
    ResponsableInscripto = 1,
    Monotributo = 2,
    Exento = 3
}

public enum StockMovementKind
{
    Venta = 0,
    Devolucion = 1,
    Ingreso = 2,
    Ajuste = 3,
    Anulacion = 4
}
