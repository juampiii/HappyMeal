using Microsoft.EntityFrameworkCore;

namespace Happymeal.Messaging.Inbox;

public static class InboxModelBuilderExtensions
{
    extension(ModelBuilder modelBuilder)
    {
        /// <summary>Adds the inbox table to the model of a service that consumes messages.</summary>
        public ModelBuilder AddInbox()
        {
            modelBuilder.Entity<InboxMessage>(inbox =>
            {
                inbox.ToTable("InboxMessages");
                // The queue is part of the key so that two consumers can share a database.
                inbox.HasKey(message => new { message.MessageId, message.Queue });
                inbox.Property(message => message.Queue).HasMaxLength(255);
            });

            return modelBuilder;
        }
    }
}
