namespace DreamMachine.Elements
{
    public struct CellColor
    {
        public float R, G, B, A;
    }

    /// <summary>
    /// One output color per cell. A parallel pass may read only that cell's inputs and write only that cell's output.
    /// </summary>
    public static class GridColorBuffer
    {
        public static CellColor ColorAt(float temp, float water, float smoke)
        {
            float r = 0.15f;
            float g = 0.35f;
            float b = 0.2f;
            if (temp > 80f)
            {
                float heat = (temp - 80f) / 400f;
                if (heat > 1f) heat = 1f;
                r = 0.4f + 0.6f * heat;
                g = 0.15f * (1f - heat);
                b = 0.02f;
            }
            if (water > 0.08f)
            {
                r = 0.1f;
                g = 0.35f;
                b = 0.75f;
            }
            if (smoke > 0.05f)
            {
                float s = smoke > 1f ? 1f : smoke;
                r = r * (1f - s) + 0.45f * s;
                g = g * (1f - s) + 0.45f * s;
                b = b * (1f - s) + 0.48f * s;
            }
            return new CellColor { R = r, G = g, B = b, A = 1f };
        }

        public static void Paint(float[] temperature, float[] water, float[] smoke, CellColor[] output)
        {
            int n = temperature.Length;
            if (water.Length < n) n = water.Length;
            if (smoke.Length < n) n = smoke.Length;
            if (output.Length < n) n = output.Length;
            for (int i = 0; i < n; i++)
                output[i] = ColorAt(temperature[i], water[i], smoke[i]);
        }
    }
}
