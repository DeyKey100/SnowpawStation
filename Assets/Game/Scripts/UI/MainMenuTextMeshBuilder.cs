using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Строит экструдированный 3D-меш пиксельной надписи «Начать новую игру»
/// по метрикам PressStart2P-Regular для страницы <see cref="MainMenuBook"/>.
/// </summary>
public static class MainMenuTextMeshBuilder
{
    public const float PixelUnit = 0.00727802f / 8f;
    public const float HalfDepth = 0.00011f;
    public const string StartNewGameLabel = "Начать новую игру";

    // 8 строк по 136 символов (17 глифов × 8 px), сверху вниз (строка 0 = py 7, строка 7 = py 0).
    private static readonly string[] StartNewGameRowsTopDown =
    {
        "##...##.................................................................................................................................",
        "##...##.................................................................................................................................",
        "##...##..#####..##...##..#####...######.##..............##...##..#####..######..##...##.#..###..........##...##..######.##.###..##...##.",
        "#######......##.##...##......##....##...##..............##...##.##...##.##...##.##...##.#.##.##.........##..###..##...#.###..##.##...##.",
        "##...##..######..######..######....##...######..........#######.##...##.######..##...##.####.##.........##.#.##..##.....##...##.##...##.",
        "##...##.##...##......##.##...##....##...##...##.........##...##.##...##.##...##..######.#.##.##.........###..##..##.....##...##..######.",
        "##...##..######......##..######....##...######..........##...##..#####..######.......##.#..###..........##...##..##.....######.......##.",
        ".................................................................................#####..................................##.......#####..",
    };

    /// <summary>
    /// Генерирует водонепроницаемый экструдированный меш с точными локальными
    /// границами и ориентацией, совпадающими с текстовыми мешами FBX-книги.
    /// </summary>
    public static Mesh CreateStartNewGameMesh()
    {
        int rows = StartNewGameRowsTopDown.Length;
        int cols = StartNewGameRowsTopDown[0].Length;

        var verts = new List<Vector3>(1024);
        var norms = new List<Vector3>(1024);
        var uvs = new List<Vector2>(1024);
        var tris = new List<int>(1536);

        // Передняя (z = +HalfDepth) и задняя (z = -HalfDepth) грани объединены
        // по горизонтальным полосам заполненных пикселей в каждой строке.
        for (int rowIndex = 0; rowIndex < rows; rowIndex++)
        {
            int py = rows - 1 - rowIndex;
            float y0 = py * PixelUnit;
            float y1 = (py + 1) * PixelUnit;

            int col = 0;
            while (col < cols)
            {
                if (!IsFilled(py, col))
                {
                    col++;
                    continue;
                }

                int colStart = col;
                while (col < cols && IsFilled(py, col))
                {
                    col++;
                }

                int colEnd = col; // exclusive
                float xRight = -colStart * PixelUnit;
                float xLeft = -colEnd * PixelUnit;

                // Передняя грань (+Z)
                AddQuad(
                    verts, norms, uvs, tris,
                    new Vector3(xLeft, y0, HalfDepth),
                    new Vector3(xRight, y0, HalfDepth),
                    new Vector3(xRight, y1, HalfDepth),
                    new Vector3(xLeft, y1, HalfDepth),
                    Vector3.forward);

                // Задняя грань (-Z)
                AddQuad(
                    verts, norms, uvs, tris,
                    new Vector3(xRight, y0, -HalfDepth),
                    new Vector3(xLeft, y0, -HalfDepth),
                    new Vector3(xLeft, y1, -HalfDepth),
                    new Vector3(xRight, y1, -HalfDepth),
                    Vector3.back);
            }
        }

        // Боковые стенки экструзии только на внешних границах заполненных пикселей.
        for (int py = 0; py < rows; py++)
        {
            float y0 = py * PixelUnit;
            float y1 = (py + 1) * PixelUnit;

            for (int col = 0; col < cols; col++)
            {
                if (!IsFilled(py, col))
                {
                    continue;
                }

                float xHigh = -col * PixelUnit;
                float xLow = -(col + 1) * PixelUnit;

                // Граница в сторону меньшего col (xHigh = -col * PixelUnit, нормаль +X)
                if (!IsFilled(py, col - 1))
                {
                    AddQuad(
                        verts, norms, uvs, tris,
                        new Vector3(xHigh, y0, HalfDepth),
                        new Vector3(xHigh, y0, -HalfDepth),
                        new Vector3(xHigh, y1, -HalfDepth),
                        new Vector3(xHigh, y1, HalfDepth),
                        Vector3.right);
                }

                // Граница в сторону большего col (xLow = -(col + 1) * PixelUnit, нормаль -X)
                if (!IsFilled(py, col + 1))
                {
                    AddQuad(
                        verts, norms, uvs, tris,
                        new Vector3(xLow, y0, -HalfDepth),
                        new Vector3(xLow, y0, HalfDepth),
                        new Vector3(xLow, y1, HalfDepth),
                        new Vector3(xLow, y1, -HalfDepth),
                        Vector3.left);
                }

                // Нижняя граница (нормаль -Y)
                if (!IsFilled(py - 1, col))
                {
                    AddQuad(
                        verts, norms, uvs, tris,
                        new Vector3(xLow, y0, -HalfDepth),
                        new Vector3(xHigh, y0, -HalfDepth),
                        new Vector3(xHigh, y0, HalfDepth),
                        new Vector3(xLow, y0, HalfDepth),
                        Vector3.down);
                }

                // Верхняя граница (нормаль +Y)
                if (!IsFilled(py + 1, col))
                {
                    AddQuad(
                        verts, norms, uvs, tris,
                        new Vector3(xLow, y1, HalfDepth),
                        new Vector3(xHigh, y1, HalfDepth),
                        new Vector3(xHigh, y1, -HalfDepth),
                        new Vector3(xLow, y1, -HalfDepth),
                        Vector3.up);
                }
            }
        }

        var mesh = new Mesh
        {
            name = StartNewGameLabel
        };
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static bool IsFilled(int py, int col)
    {
        if (py < 0 || py >= StartNewGameRowsTopDown.Length)
        {
            return false;
        }

        string row = StartNewGameRowsTopDown[StartNewGameRowsTopDown.Length - 1 - py];
        if (col < 0 || col >= row.Length)
        {
            return false;
        }

        return row[col] == '#';
    }

    private static void AddQuad(
        List<Vector3> verts,
        List<Vector3> norms,
        List<Vector2> uvs,
        List<int> tris,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 d,
        Vector3 normal)
    {
        int start = verts.Count;
        verts.Add(a);
        verts.Add(b);
        verts.Add(c);
        verts.Add(d);

        norms.Add(normal);
        norms.Add(normal);
        norms.Add(normal);
        norms.Add(normal);

        uvs.Add(Vector2.zero);
        uvs.Add(Vector2.right);
        uvs.Add(Vector2.one);
        uvs.Add(Vector2.up);

        if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) > 0f)
        {
            tris.Add(start);
            tris.Add(start + 1);
            tris.Add(start + 2);
            tris.Add(start);
            tris.Add(start + 2);
            tris.Add(start + 3);
        }
        else
        {
            tris.Add(start);
            tris.Add(start + 2);
            tris.Add(start + 1);
            tris.Add(start);
            tris.Add(start + 3);
            tris.Add(start + 2);
        }
    }
}
