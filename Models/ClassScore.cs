namespace YMH219_ImageClassifier.Models;

/// <summary>Tek bir sınıf için tahmin edilen güven skorunu temsil eder.</summary>
public sealed class ClassScore
{
    public ClassScore(string label, double probability)
    {
        Label = label;
        Probability = Math.Clamp(probability, 0.0, 1.0);
    }

    /// <summary>Kategori adı.</summary>
    public string Label { get; }

    /// <summary>0 ile 1 arasında olasılık değeri.</summary>
    public double Probability { get; }

    /// <summary>0 ile 100 arasında yüzde cinsinden güven skoru.</summary>
    public double Percentage => Probability * 100.0;
}
