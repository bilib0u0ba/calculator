namespace sigma;

internal class Mean
{
    internal static decimal Arith(List<decimal> nums)
    {
        return nums.Sum() / nums.Count;
    }
    internal static decimal Geom(List<decimal> nums)
    {
        decimal result = 1;
        for (int i=0; i < nums.Count; i++)
        {
            result *= nums[i];            
        }
        return (decimal)Math.Pow((double)result, Math.Pow(nums.Count, -1));
    }
    internal static decimal Harm(List<decimal> nums)
    {
        return nums.Count / nums.Sum(x => 1m / x);
    }
    internal static decimal S(List<decimal> nums) // среднеe квадратическое
    {
        var squaredNums = new List<decimal>(nums.Count);
        for (int i = 0; i < nums.Count; i++)
        {
            squaredNums.Add((decimal)Math.Pow((double)nums[i], 2));
        }
        return (decimal)Math.Sqrt((double)Arith(squaredNums));
    }

    internal static decimal D(List<decimal> nums)
    {
        return (decimal)(Math.Pow((double)S(nums), 2) - Math.Pow((double)Arith(nums), 2));
    }

    internal static object Median(List<decimal> nums)
    {
        if (nums.Count % 2 != 0) 
            return nums[(nums.Count-1)/2];

        else return (nums[nums.Count/2-1] + nums[nums.Count/2])/2;
    }
}
