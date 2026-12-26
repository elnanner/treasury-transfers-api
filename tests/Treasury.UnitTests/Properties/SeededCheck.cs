using CsCheck;

namespace Treasury.UnitTests.Properties;

/// <summary>
/// Corre una propiedad siempre sobre los mismos casos. El <c>seed:</c> de CsCheck solo fija el primer caso de una
/// corrida (el resto sale del reloj), así que acá cada caso tiene su semilla, derivada de una semilla fija. Los casos
/// cambian solo si cambian la semilla, el generador o la versión de CsCheck.
/// </summary>
internal static class SeededCheck
{
    private const ulong MasterSeed = 20261226UL;
    private const int Cases = 2000;
    private const int ShrinkIterations = 10_000;

    public static void Sample<T>(Gen<T> gen, Action<T> assert)
    {
        var master = new PCG(1, MasterSeed);

        for (var i = 0; i < Cases; i++)
        {
            var seed = new PCG(1, master.Next64()).ToString();
            try
            {
                gen.Sample(assert, seed: seed, iter: 1, threads: 1);
            }
            catch (CsCheckException)
            {
                // Recién con un fallo se busca un caso más chico. Esa búsqueda sí es al azar: cambia el caso que se
                // informa, no que el test falle.
                gen.Sample(assert, seed: seed, iter: ShrinkIterations, threads: 1);
                throw;
            }
        }
    }
}
