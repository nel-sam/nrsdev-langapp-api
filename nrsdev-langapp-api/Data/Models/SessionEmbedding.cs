namespace Models;

public class SessionEmbedding
{
    public string UserId { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string Embedding { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    // Constructor for Dapper mapping
    public SessionEmbedding (string UserId, string Summary, string Embedding, string CreatedAt)
    {
        this.UserId = UserId.ToString();
        this.Summary = Summary.ToString();
        this.Embedding = Embedding.ToString();
        this.CreatedAt = DateTime.Parse(CreatedAt);
    }

        public SessionEmbedding (string UserId, string Summary, string Embedding, DateTime CreatedAt)
    {
        this.UserId = UserId.ToString();
        this.Summary = Summary.ToString();
        this.Embedding = Embedding.ToString();
        this.CreatedAt = CreatedAt;
    }
}   
