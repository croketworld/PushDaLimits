using PushDaLimits.Core.Configuration;

namespace PushDaLimits.Core.Git;

public sealed record ProjectGitStatus(ProjectRegistration Project, RepositorySnapshot Snapshot);
