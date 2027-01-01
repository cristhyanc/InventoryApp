using System.Reflection;
using Inventory.Application.Feedback.Retention;
using Inventory.Domain.Feedback;
using Inventory.Infrastructure.Feedback;
using InventoryApi.Tests.Http;
using Microsoft.Extensions.Logging;
using Xunit;

namespace InventoryApi.Tests.Infrastructure.Feedback;

/// <summary>
/// The one place <see cref="IFeedbackRetentionLog"/>'s events become log lines (issue #1434).
///
/// <para>What matters here is the thing the feature exists for: <strong>a reply address must never
/// reach a log</strong>. A run whose whole purpose is to stop holding a customer's email address
/// would be undone exactly by writing that address into the log on the way out, and a log line is the
/// one artefact of this run that leaves the business's own boundary.</para>
///
/// <para>So it is asserted twice over. Every event is emitted and its rendered text and structured
/// properties are checked to carry nothing but counts and the business key; and the port itself is
/// checked to have <em>no parameter anywhere</em> that could carry an address, a message or a feedback
/// id - which is what makes the first assertion structural rather than a matter of care.</para>
/// </summary>
public class FeedbackRetentionLoggingTests
{
    private const int BusinessId = 42;

    /// <summary>
    /// A value that must never appear. It is not given to the log anywhere - there is no parameter for
    /// it - so its absence is asserted over everything the log emits for a business that had an
    /// address erased.
    /// </summary>
    private const string Address = "customer@example.com";

    [Fact]
    public void Every_event_carries_only_counts_and_business_keys()
    {
        var logger = new CapturingLogger<LoggingFeedbackRetentionLog>();
        var log = new LoggingFeedbackRetentionLog(logger);

        log.RetentionStarted();
        log.SweepStarted(3);
        log.BusinessErased(BusinessId, new FeedbackReplyEmailErasure(5, 2));
        log.BusinessFailed(BusinessId, nameof(InvalidOperationException));
        log.BusinessListFailed("SqliteException");
        log.SweepCompleted(3, 5);
        log.RetentionStopped();

        Assert.Equal(7, logger.Entries.Count);
        Assert.All(logger.Entries, entry => Assert.DoesNotContain(Address, entry.Message, StringComparison.OrdinalIgnoreCase));
        Assert.All(logger.Entries, entry => Assert.DoesNotContain("@", entry.Message, StringComparison.Ordinal));
        Assert.All(
            logger.Entries,
            entry => Assert.All(
                entry.Properties.Values,
                value => Assert.DoesNotContain("@", value ?? string.Empty, StringComparison.Ordinal)));
    }

    /// <summary>
    /// The start-up line states the cadence and the retention the run is actually going to apply, read
    /// from the runner and the policy rather than restated, so a changed interval cannot leave an
    /// operator reading a stale promise in the log.
    /// </summary>
    [Fact]
    public void The_startup_line_states_the_real_cadence_and_retention()
    {
        var logger = new CapturingLogger<LoggingFeedbackRetentionLog>();

        new LoggingFeedbackRetentionLog(logger).RetentionStarted();

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal(
            ((int)FeedbackReplyEmailRetentionRunner.FirstSweepDelay.TotalMinutes).ToString(
                System.Globalization.CultureInfo.InvariantCulture),
            entry.Properties["FirstSweepMinutes"]);
        Assert.Equal("24", entry.Properties["SweepIntervalHours"]);
        Assert.Equal("90", entry.Properties["RetentionDays"]);
    }

    /// <summary>
    /// One business's erasure is an information line carrying its key and two counts as structured
    /// properties, so Azure Monitor exports them as queryable dimensions rather than only as a
    /// sentence.
    /// </summary>
    [Fact]
    public void A_businesss_erasure_names_the_business_and_its_counts()
    {
        var logger = new CapturingLogger<LoggingFeedbackRetentionLog>();

        new LoggingFeedbackRetentionLog(logger)
            .BusinessErased(BusinessId, new FeedbackReplyEmailErasure(5, 2));

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal("42", entry.Properties["BusinessId"]);
        Assert.Equal("5", entry.Properties["Erased"]);
        Assert.Equal("2", entry.Properties["Batches"]);
    }

    /// <summary>
    /// A business whose erasure failed is a warning naming the business and the failure's type, never
    /// its message: an exception message can quote what it was given.
    /// </summary>
    [Fact]
    public void A_failed_business_is_one_warning_naming_the_business_and_the_failure_type()
    {
        var logger = new CapturingLogger<LoggingFeedbackRetentionLog>();

        new LoggingFeedbackRetentionLog(logger).BusinessFailed(BusinessId, nameof(InvalidOperationException));

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal("42", entry.Properties["BusinessId"]);
        Assert.Equal(nameof(InvalidOperationException), entry.Properties["FailureType"]);
        Assert.Null(entry.Exception);
    }

    /// <summary>
    /// The structural half: no method on the port takes anything that could carry a customer's words
    /// or address. Only integers, the erasure's two counts and a failure type name are expressible, so
    /// nothing wider can reach a sink by somebody forgetting to withhold it.
    /// </summary>
    [Fact]
    public void The_port_has_no_parameter_that_could_carry_a_customers_data()
    {
        var parameters = typeof(IFeedbackRetentionLog)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .SelectMany(method => method.GetParameters())
            .ToArray();

        Assert.All(
            parameters,
            parameter => Assert.Contains(
                parameter.ParameterType,
                new[] { typeof(int), typeof(string), typeof(FeedbackReplyEmailErasure) }));

        // The one free-text parameter anywhere on the port is a failure type name, and it is the only
        // string: there is no message, note, address, product name or selection code parameter.
        Assert.Equal(
            ["failureType", "failureType"],
            parameters.Where(parameter => parameter.ParameterType == typeof(string))
                .Select(parameter => parameter.Name)
                .ToArray());

        // And the record that travels with a business's line is two counts and nothing else.
        Assert.Equal(
            [typeof(int), typeof(int)],
            typeof(FeedbackReplyEmailErasure)
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.Name is nameof(FeedbackReplyEmailErasure.Erased)
                    or nameof(FeedbackReplyEmailErasure.Batches))
                .Select(property => property.PropertyType)
                .ToArray());
        Assert.Equal(
            2,
            typeof(FeedbackReplyEmailErasure)
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Length);
    }

    /// <summary>
    /// The retention the log reports is the policy's own 90 days, so the line an operator reads and the
    /// rule the statement applies cannot drift apart.
    /// </summary>
    [Fact]
    public void The_retention_reported_is_the_policys_own()
    {
        Assert.Equal(90, (int)CustomerFeedbackRetentionPolicy.ReplyEmailRetention.TotalDays);
    }
}
