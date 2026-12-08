# SiSCLOUD Point Of Sale

Punto de venta de escritorio para Windows 10 o posterior. Está hecho en C# y .NET 10, guarda todo en SQL Server y está pensado para un mostrador: vender rápido, manejar mesas, abrir y cerrar la caja, y llevar clientes con cuenta corriente.

El circuito se parece al de un POS de comercio y gastronomía: familias de productos, ticket a la derecha, mesas por zona, arqueo, promociones y listas de precio. Es un sistema propio. No incluye factura electrónica de ARCA, Mercado Pago ni los servicios en la nube de otros productos. Los tickets dicen **documento no fiscal**.

## Qué se puede hacer

- Vender en mostrador o en una mesa. El mismo producto se agrupa en una línea.
- Buscar por nombre, código o código de barras. También vale `2*1001` para cargar dos unidades.
- Cobrar con efectivo, débito, crédito, transferencia, QR o cuenta corriente, y ver el vuelto.
- Dejar una venta en espera y retomarla.
- Mandar una comanda con lo que todavía no se envió a cocina.
- Abrir la caja con un fondo, anotar ingresos y egresos, y cerrar con arqueo.
- Armar el mapa de mesas por zona (Salón, Terraza, Patio) y moverlas.
- Cargar productos, familias, proveedores, promociones, stock e ingresos de mercadería.
- Llevar clientes, saldo y cobro de cuenta corriente.
- Ver las ventas del día, reimprimir, anular o devolver.
- Abrir una pantalla para el cliente, incluso en un segundo monitor.
- Imprimir el ticket o el cierre con el cuadro de impresión de Windows.

Atajos en la venta: **F2** buscar, **F4** cliente, **F8** descuento, **F9** mesas o mostrador, **F12** cobrar, **Ctrl+O** menú.

## Datos de muestra

La primera conexión crea la base y carga un comercio de ejemplo, La Ben, con productos, 12 mesas y estos usuarios:

| Usuario | Clave | Para qué |
| --- | --- | --- |
| admin | Admin123! | Configuración y usuarios |
| encargado | Encargado123! | Productos, anulaciones y reportes |
| caja | Caja123! | Vender y manejar la caja |

Conviene cambiar esas claves en Configuración antes de usarlo en el local. El CUIT `30-71234567-1` también es de ejemplo.

## Qué necesitás

- Windows 10 de 64 bits, versión 1809 o posterior, o Windows 11.
- SQL Server, SQL Server Express o LocalDB. El programa no trae el motor de base.
- Para compilar: [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0) o Visual Studio 2026 con la carga de trabajo de escritorio de .NET.

## Cómo correrlo

1. Copiá esta carpeta a `D:\LaBen\SiSCLOUD Point Of Sale` si querés el fuente ahí.
2. Abrí `SiSCLOUD.AllInOne.slnx`.
3. Ejecutá el proyecto de escritorio:

```powershell
dotnet run --project src\SiSCLOUD.Pos.Desktop
```

4. En la primera pantalla completá el servidor SQL. Ejemplos:

- `localhost`
- `.\SQLEXPRESS`
- `(localdb)\MSSQLLocalDB`
- `192.168.0.20`

La base por defecto es `SiSCLOUD_AllInOne`. Si el usuario de SQL puede crear bases, el programa la crea y aplica el esquema. Con autenticación de Windows no hace falta clave. La conexión queda en `%LocalAppData%\SiSCLOUD Point Of Sale\settings.json`.

## Publicar e instalar

En la PC de desarrollo, desde PowerShell:

```powershell
.\scripts\publicar-windows.ps1
```

Eso genera una aplicación autocontenida (no hace falta instalar .NET en la caja) en `D:\LaBen\SiSCLOUD Point Of Sale\SiSCLOUD.exe`.

Para elegir otra carpeta:

```powershell
.\scripts\publicar-windows.ps1 -Salida D:\dist\win-x64
```

Si además querés un asistente de instalación, publicá a `dist\win-x64` y compilá `installer\SiSCLOUD.iss` con Inno Setup 6. El instalador propone la misma carpeta `D:\LaBen\SiSCLOUD Point Of Sale`.

## Pruebas

```powershell
dotnet test
```

Cubren el cálculo de IVA incluido, el tope de descuento, el vuelto, el stock, la caja, las mesas, la cuenta corriente, la anulación y la devolución. En esta máquina se probaron contra SQLite. En Windows, la aplicación usa SQL Server.

## Cómo está armado

- `src/SiSCLOUD.Pos.Domain`: precios con IVA incluido, topes, vuelto y el texto del ticket.
- `src/SiSCLOUD.Pos.Infrastructure`: EF Core 10, SQL Server y la operación de venta, caja, mesas y stock.
- `src/SiSCLOUD.Pos.Desktop`: la aplicación WPF.
- `tests`: las pruebas del circuito.

Los precios se cargan con IVA incluido, como en el mostrador. El ticket discrimina el IVA contenido. Una promoción no puede pasar el tope del producto ni el de la caja. El efectivo de más se vuelve vuelto; una tarjeta o la cuenta corriente no pueden superar el total.
