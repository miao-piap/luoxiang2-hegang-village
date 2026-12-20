using UnityEngine;

/// Village zones for DioramaVillageBuilder: gate (paifang/shop/
/// locust tree), inner village (houses/ancestral hall) and the
/// final arena (bell tower/banners), all modeled geometry in
/// the street diorama's unified dusk palette.
public static partial class DioramaVillageBuilder
{
    static void BuildGate(Batch b)
    {
        // paifang at x=43: pillars, beams, tiled caps, plaque
        foreach (float px in new[] { 40.9f, 45.1f })
        {
            b.Box("stone_grey", px, 0.3f, 1.1f, 0.8f, 0.6f, 0.8f);
            b.CylY("banner_red", px, 1.85f, 1.1f, 0.42f, 3.1f);
            b.Box("gold_trim", px, 3.05f, 1.1f, 0.55f, 0.18f, 0.55f);
        }
        foreach (float px in new[] { 38.9f, 47.1f })
        {
            b.CylY("banner_red", px, 1.55f, 1.35f, 0.34f, 3.1f);
            Roof(b, px, 3.1f, 1.35f, 1.7f, 1.3f, 0.4f);
        }
        b.Box("trim_wood", 43f, 2.92f, 1.1f, 5.6f, 0.42f, 0.5f);
        b.Box("trim_wood", 43f, 2.28f, 1.1f, 4.6f, 0.3f, 0.42f);
        b.Box("trim_dark", 43f, 2.92f, 0.82f, 2.2f, 0.62f, 0.1f);
        b.Box("gold_trim", 43f, 3.18f, 0.76f, 2.34f, 0.12f, 0.06f);
        b.Box("gold_trim", 43f, 2.66f, 0.76f, 2.34f, 0.12f, 0.06f);
        Roof(b, 43f, 3.18f, 1.1f, 6.6f, 1.7f, 0.55f);
        Lantern(b, 41.6f, 1.95f, 0.75f, 1.1f);
        Lantern(b, 44.4f, 1.95f, 0.75f, 1.1f);
        StoneLion(b, 40.2f, 0.55f, false);
        StoneLion(b, 45.8f, 0.55f, true);
        b.CylY("stone_grey", 39.2f, 0.35f, 0.4f, 0.4f, 0.7f);
        b.CylY("stone_grey", 46.8f, 0.35f, 0.4f, 0.4f, 0.7f);
        // notice board, veg baskets, village shop, locust tree
        b.Box("trim_wood", 47.6f, 0.95f, 1.6f, 1.3f, 1.5f, 0.12f);
        b.Box("plaster", 47.6f, 1.05f, 1.52f, 1.1f, 1.15f, 0.05f);
        Roof(b, 47.6f, 1.78f, 1.6f, 1.7f, 0.8f, 0.3f);
        foreach (float bx in new[] { 48.6f, 49.3f })
        {
            b.CylY("crate", bx, 0.22f, 0.5f, 0.62f, 0.44f);
            b.Ball("field_green", bx, 0.5f, 0.5f, 0.55f, 0.35f, 0.55f);
        }
        House(b, 51.5f, 5.2f, 3.1f, "brick_red", true);
        b.Box("awning_teal", 51.5f, 2.15f, 1.55f, 4.4f, 0.09f, 1.1f,
              rotX: -22f);
        for (int i = 0; i < 4; i++)
            b.Box("crate", 49.6f + i * 0.62f, 0.3f, 1.35f,
                  0.55f, 0.6f, 0.55f);
        b.Ball("jar_clay", 53.9f, 0.42f, 1.2f, 0.75f, 0.85f, 0.75f);
        House(b, 55.2f, 3.6f, 2.7f, "wall_teal", false);
        Tree(b, 57.3f, 1.15f, 1.25f);
        Lantern(b, 56.7f, 2.5f, 1.0f);
        Lantern(b, 57.9f, 2.7f, 1.0f);
    }

    static void BuildInner(Batch b)
    {
        // alley arch
        foreach (float px in new[] { 59.7f, 61.9f })
            b.Box("brick_red", px, 1.5f, 2.2f, 0.7f, 3.0f, 0.9f);
        b.Box("brick_red", 60.8f, 3.15f, 2.2f, 3.4f, 0.5f, 0.95f);
        Roof(b, 60.8f, 3.42f, 2.2f, 4.0f, 1.5f, 0.5f);
        Lantern(b, 60.8f, 2.55f, 1.65f);
        House(b, 64.6f, 4.8f, 3.0f, "brick_red", true);
        House(b, 69.8f, 4.4f, 2.8f, "plaster", true);
        House(b, 74.6f, 4.6f, 3.2f, "wall_cream", false);
        House(b, 78.9f, 3.8f, 2.7f, "brick_red", true);
        // clothesline, chili strings, bicycle-ish, stone table
        foreach (float px in new[] { 62.4f, 65.6f })
            b.CylY("bamboo", px, 1.5f, 1.5f, 0.09f, 3.0f);
        b.Box("trim_dark", 64f, 2.95f, 1.5f, 3.3f, 0.03f, 0.03f);
        string[] cloth = { "cloth_blue", "cloth_pink", "plaster",
                           "awning_teal" };
        for (int i = 0; i < 4; i++)
            b.Box(cloth[i], 62.9f + i * 0.75f, 2.55f, 1.5f,
                  0.62f, 0.8f, 0.05f);
        foreach (float cx in new[] { 67.2f, 76.9f })
            for (int i = 0; i < 5; i++)
                b.Ball("banner_red", cx, 2.9f - i * 0.24f, 1.55f,
                       0.2f, 0.3f, 0.2f);
        b.CylY("stone_grey", 66.2f, 0.42f, 0.9f, 1.15f, 0.14f);
        b.CylY("stone_grey", 66.2f, 0.2f, 0.9f, 0.4f, 0.4f);
        foreach (float sx in new[] { 65.4f, 67.0f })
            b.CylY("stone_grey", sx, 0.24f, 0.9f, 0.45f, 0.48f);
        // well, grain sacks, chimney smoke pots
        b.CylY("stone_grey", 71.8f, 0.42f, 1.5f, 1.25f, 0.85f);
        b.CylY("water", 71.8f, 0.86f, 1.5f, 1.0f, 0.06f);
        foreach (float px in new[] { 71.15f, 72.45f })
            b.CylY("trim_wood", px, 1.15f, 1.5f, 0.12f, 2.3f);
        Roof(b, 71.8f, 2.32f, 1.5f, 2.0f, 1.4f, 0.45f);
        foreach (float sx in new[] { 73.4f, 73.95f, 73.65f })
            b.Ball("hay", sx, sx > 73.8f ? 0.75f : 0.38f, 1.15f,
                   0.62f, 0.7f, 0.6f);
        b.Box("brick_dark", 75.6f, 3.85f, 3.4f, 0.5f, 1.0f, 0.5f);
        // ancestral hall: steps, columns, double roof, plaque
        float hx = 82.4f;
        for (int i = 0; i < 3; i++)
            b.Box("stone_grey", hx, 0.09f + i * 0.13f,
                  1.55f - i * 0.28f, 5.6f - i * 0.5f, 0.18f, 0.55f);
        b.Box("brick_dark", hx, 1.75f, 3.3f, 6.2f, 3.5f, 2.4f);
        b.Box("trim_dark", hx, 1.45f, 2.05f, 2.0f, 2.5f, 0.12f);
        b.Box("win_warm", hx, 1.55f, 1.98f, 1.1f, 1.3f, 0.06f);
        b.Box("trim_wood", hx, 1.55f, 1.94f, 0.07f, 1.3f, 0.04f);
        b.Box("trim_wood", hx, 1.55f, 1.94f, 1.1f, 0.07f, 0.04f);
        foreach (float px in new[] { -2.7f, -1.35f, 1.35f, 2.7f })
            b.CylY("banner_red", hx + px, 1.8f, 1.95f, 0.34f, 3.4f);
        b.Box("trim_wood", hx, 3.45f, 2.1f, 6.6f, 0.4f, 0.5f);
        b.Box("trim_dark", hx, 3.45f, 1.82f, 2.4f, 0.6f, 0.1f);
        b.Box("gold_trim", hx, 3.45f, 1.76f, 2.54f, 0.12f, 0.06f);
        Roof(b, hx, 3.68f, 3.0f, 7.6f, 3.4f, 0.95f);
        Lantern(b, hx - 2.7f, 2.75f, 1.55f, 1.15f);
        Lantern(b, hx + 2.7f, 2.75f, 1.55f, 1.15f);
        StoneLion(b, hx - 3.6f, 0.7f, false);
        StoneLion(b, hx + 3.6f, 0.7f, true);
        Bamboo(b, 58.6f, -1.7f);
        Bamboo(b, 86.2f, -1.7f);
    }

    static void Bamboo(Batch b, float x, float z)
    {
        for (int i = 0; i < 5; i++)
        {
            float bx = x + (i - 2) * 0.22f;
            b.CylY("bamboo", bx, 2.1f, z, 0.11f, 4.6f);
            b.Ball("leaf", bx, 4.35f, z, 0.85f, 0.7f, 0.6f);
        }
    }

    static void BuildFinal(Batch b)
    {
        House(b, 89.5f, 4.6f, 3.0f, "brick_dark", true);
        House(b, 105.2f, 4.8f, 3.1f, "plaster", true);
        // arena back wall + gate arch (world end reads closed)
        b.Box("brick_red", 95f, 1.35f, 4.3f, 13f, 2.7f, 0.7f);
        foreach (float wx in new[] { 90.5f, 99.5f })
            Window(b, wx, 1.75f, 3.95f, true);
        foreach (float wx in new[] { 88.6f, 101.4f })
            b.Box("banner_red", wx, 1.5f, 3.92f, 0.5f, 1.9f, 0.06f);
        b.Box("trim_dark", 95f, 1.9f, 3.9f, 2.6f, 1.5f, 0.08f);
        b.Box("gold_trim", 95f, 1.9f, 3.84f, 2.74f, 0.12f, 0.06f);
        b.Box("gold_trim", 95f, 1.22f, 3.84f, 2.74f, 0.12f, 0.06f);
        Lantern(b, 93.4f, 2.5f, 3.55f);
        Lantern(b, 96.6f, 2.5f, 3.55f);
        Roof(b, 95f, 2.72f, 4.3f, 13.8f, 1.5f, 0.55f);
        foreach (float px in new[] { 93.2f, 96.8f })
            b.Box("brick_dark", px, 1.7f, 3.85f, 0.8f, 3.4f, 0.8f);
        b.Box("trim_wood", 95f, 3.35f, 3.85f, 4.8f, 0.45f, 0.6f);
        Roof(b, 95f, 3.6f, 3.85f, 5.8f, 1.7f, 0.6f);
        b.Box("trim_dark", 95f, 3.35f, 3.52f, 2.0f, 0.58f, 0.1f);
        b.Box("gold_trim", 95f, 3.35f, 3.46f, 2.14f, 0.12f, 0.06f);
        // bell tower at x=100
        foreach (float px in new[] { 98.9f, 101.1f })
        foreach (float pz in new[] { 2.2f, 3.3f })
            b.CylY("banner_red", px, 1.9f, pz, 0.32f, 3.8f);
        b.Box("trim_wood", 100f, 3.75f, 2.75f, 3.2f, 0.35f, 1.9f);
        Roof(b, 100f, 3.95f, 2.75f, 4.0f, 2.6f, 0.8f);
        b.CylY("trim_dark", 100f, 3.35f, 2.75f, 0.09f, 0.7f);
        b.Ball("bell_bronze", 100f, 3.05f, 2.75f, 0.55f, 0.5f, 0.55f);
        b.CylY("bell_bronze", 100f, 2.55f, 2.75f, 0.95f, 0.85f);
        b.CylY("bell_bronze", 100f, 2.08f, 2.75f, 1.25f, 0.32f);
        b.CylY("gold_trim", 100f, 1.9f, 2.75f, 1.32f, 0.1f);
        b.Box("stone_grey", 100f, 0.18f, 2.75f, 3.0f, 0.36f, 2.0f);
        // banner poles + lantern strings over the arena
        foreach (float px in new[] { 87.8f, 91.5f, 98.5f, 103f })
        {
            b.CylY("trim_wood", px, 2.0f, 1.3f, 0.14f, 4.0f);
            b.Box("banner_red", px + 0.42f, 3.15f, 1.3f,
                  0.72f, 1.6f, 0.06f);
            b.Box("gold_trim", px + 0.42f, 2.38f, 1.3f,
                  0.72f, 0.14f, 0.07f);
        }
        for (int i = 0; i < 9; i++)
        {
            float x = 88.5f + i * 1.85f;
            float y = 4.15f - Mathf.Sin(i / 8f * Mathf.PI) * 0.4f;
            Lantern(b, x, y, 1.15f, 0.8f);
        }
        StoneLion(b, 92.6f, 0.6f, false);
        StoneLion(b, 97.4f, 0.6f, true);
        Tree(b, 102.8f, 1.1f, 1.1f);
        Bamboo(b, 107.3f, -1.7f);
        Bamboo(b, 86.6f, 2.0f);
    }

}
