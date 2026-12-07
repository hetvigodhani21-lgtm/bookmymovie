using BookMyMovie.Web.Models;

namespace BookMyMovie.Web.Services;

public static class SeatLayout
{
    public const string RowLetters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    public const int MaxRows = 26;
    public const int MaxSeatsPerRow = 40;

    /// <summary>
    /// Builds the seats for a screen. Row A is nearest the screen; the rows furthest back are recliners,
    /// the rows in front of them premium, and the rest regular.
    /// </summary>
    public static List<Seat> Generate(int rows, int seatsPerRow, int reclinerRows, int premiumRows)
    {
        if (rows is < 1 or > MaxRows) throw new ArgumentOutOfRangeException(nameof(rows));
        if (seatsPerRow is < 1 or > MaxSeatsPerRow) throw new ArgumentOutOfRangeException(nameof(seatsPerRow));

        var seats = new List<Seat>(rows * seatsPerRow);
        for (var rowIndex = 0; rowIndex < rows; rowIndex++)
        {
            var rowsFromBack = rows - 1 - rowIndex;
            var category = rowsFromBack < reclinerRows
                ? SeatCategory.Recliner
                : rowsFromBack < reclinerRows + premiumRows ? SeatCategory.Premium : SeatCategory.Regular;

            for (var number = 1; number <= seatsPerRow; number++)
            {
                seats.Add(new Seat { Row = RowLetters[rowIndex].ToString(), Number = number, Category = category });
            }
        }

        return seats;
    }

    public static string DisplayName(SeatCategory category) => category switch
    {
        SeatCategory.Recliner => "Recliner",
        SeatCategory.Premium => "Premium",
        _ => "Regular",
    };
}
