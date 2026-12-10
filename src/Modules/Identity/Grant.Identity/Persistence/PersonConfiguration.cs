using Grant.Identity.Domain;
using Grant.SharedKernel.Concurrency;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Grant.Identity.Persistence;

internal sealed class PersonConfiguration : IEntityTypeConfiguration<Person>
{
    public void Configure(EntityTypeBuilder<Person> builder)
    {
        builder.ToTable("people");
        builder.HasKey(person => person.Subject);
        builder.Property(person => person.Subject).ValueGeneratedNever();

        // Groups as an array: "the people whose groups overlap these" (the members of an owner
        // group) is array overlap, which a GIN index serves.
        builder.PrimitiveCollection(person => person.Groups).IsRequired();
        builder.HasIndex(person => person.Groups).HasMethod("gin");
        builder.HasIndex(person => person.LastSeenAt);

        // Two sign-ins or refreshes of the same person saved at once: the second save fails
        // instead of overwriting newer claims, and the handler compares again (#96).
        builder.HasRowVersion();
    }
}
