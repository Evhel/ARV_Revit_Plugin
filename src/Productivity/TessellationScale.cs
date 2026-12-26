using System;

namespace ARV.Productivity
{
    internal static class TessellationScale
    {
        // Revit's native tessellator rejects small positive Accuracy values even
        // though its public validator/documentation accept them. Normalize BOTH
        // lengths and tolerance, then invert the vertices; never coarsen the mesh.
        // 0.01 ft is a normalization target, not a claimed universal API minimum.
        internal const double NativeAccuracyTarget = 0.01;
        internal static double Factor(double requestedAccuracy)
        {
            if (!(requestedAccuracy > 0) || double.IsInfinity(requestedAccuracy))
                throw new ArgumentException("Точность тесселяции должна быть положительным конечным числом.");
            double factor=1;
            while (requestedAccuracy*factor < NativeAccuracyTarget)
            {
                factor*=2;
                if (double.IsInfinity(factor) || factor>1073741824)
                    throw new ArgumentException("Слишком малый допуск тесселяции.");
            }
            if (requestedAccuracy*factor>30000)
                throw new ArgumentException("Слишком большой допуск тесселяции.");
            return factor;
        }
    }
}
