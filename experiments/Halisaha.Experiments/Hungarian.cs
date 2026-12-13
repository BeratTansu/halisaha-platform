namespace Halisaha.Experiments;

/// <summary>
/// Macar algoritması (Kuhn 1955; burada potansiyelli O(n³) sürümü): n kişiyi n yere, toplam maliyet en düşük olacak biçimde
/// atar. Atama problemi parçalanabilir olduğunda (her kişinin maliyeti yalnızca kendi yerine bağlıysa) kesin ve polinom zamanlıdır.
/// </summary>
public static class Hungarian
{
    /// <summary>En düşük toplam maliyet ve atama: <c>assignment[satır] = sütun</c>.</summary>
    public static (double Cost, int[] Assignment) Solve(double[,] cost)
    {
        ArgumentNullException.ThrowIfNull(cost);
        var n = cost.GetLength(0);
        if (cost.GetLength(1) != n)
        {
            throw new ArgumentException("The cost matrix must be square.", nameof(cost));
        }

        if (n == 0)
        {
            return (0, []);
        }

        // 1 tabanlı: u satır, v sütun potansiyelleri; p[j] sütun j'ye atanan satır; way yolun geri izi.
        var u = new double[n + 1];
        var v = new double[n + 1];
        var p = new int[n + 1];
        var way = new int[n + 1];
        var minv = new double[n + 1];
        var used = new bool[n + 1];
        for (var i = 1; i <= n; i++)
        {
            p[0] = i;
            var j0 = 0;
            Array.Fill(minv, double.PositiveInfinity);
            Array.Fill(used, false);
            do
            {
                used[j0] = true;
                var i0 = p[j0];
                var delta = double.PositiveInfinity;
                var j1 = 0;
                for (var j = 1; j <= n; j++)
                {
                    if (used[j])
                    {
                        continue;
                    }

                    var current = cost[i0 - 1, j - 1] - u[i0] - v[j];
                    if (current < minv[j])
                    {
                        minv[j] = current;
                        way[j] = j0;
                    }

                    if (minv[j] < delta)
                    {
                        delta = minv[j];
                        j1 = j;
                    }
                }

                for (var j = 0; j <= n; j++)
                {
                    if (used[j])
                    {
                        u[p[j]] += delta;
                        v[j] -= delta;
                    }
                    else
                    {
                        minv[j] -= delta;
                    }
                }

                j0 = j1;
            }
            while (p[j0] != 0);

            do
            {
                var j1 = way[j0];
                p[j0] = p[j1];
                j0 = j1;
            }
            while (j0 != 0);
        }

        var assignment = new int[n];
        for (var j = 1; j <= n; j++)
        {
            assignment[p[j] - 1] = j - 1;
        }

        var total = 0.0;
        for (var i = 0; i < n; i++)
        {
            total += cost[i, assignment[i]];
        }

        return (total, assignment);
    }
}
