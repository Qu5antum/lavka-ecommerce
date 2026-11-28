namespace App.DTOs;


public class FilterRequest
{
    private int _limit = 50;
    private int _offset = 0;

    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }

    public int Limit
    {
        get => _limit;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _limit = value;
        }
    }

    public int Offset
    {
        get => _offset;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _offset = value;
        }
    }
}