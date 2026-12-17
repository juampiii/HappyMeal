using Microsoft.EntityFrameworkCore;

namespace Happymeal.Messaging.Outbox;

public static class OutboxModelBuilderExtensions
{
    extension(ModelBuilder modelBuilder)
    {
        /// <summary>
        /// Adds the outbox table, in the default schema of the context, to the model of a service that publishes
        /// messages.
        /// </summary>
        public ModelBuilder AddOutbox()
        {
            modelBuilder.Entity<OutboxMessage>(outbox =>
            {
                outbox.ToTable("OutboxMessages");
                outbox.HasKey(message => message.Id);
                outbox.Property(message => message.Id).ValueGeneratedNever();
                outbox.Property(message => message.Type).HasMaxLength(OutboxMessage.MaxTypeLength).IsRequired();
                outbox.Property(message => message.Payload).IsRequired();
                outbox.Property(message => message.Error).HasMaxLength(OutboxMessage.MaxErrorLength);
                outbox.Property(message => message.TraceParent).HasMaxLength(OutboxMessage.MaxTraceParentLength);

                // The dispatcher polls only pending rows.
                outbox.HasIndex(message => message.OccurredOn).HasFilter("\"ProcessedOn\" IS NULL");
            });

            return modelBuilder;
        }
    }
}
