# Where Studio commits generated code

## Contents

- The default: a repository Studio keeps
- Connect the team's repository
- One application in its own repository or folder
- Which arrangement when
- Anti-patterns

Read this when Studio generates the code (step 4 of the route) and you must know where that code lands, or
why no pull request appears. It does not apply when you render or write code in a local repository yourself.

## The default: a repository Studio keeps

Every Studio project has a repository. Until a person connects one, it is a local repository kept by Studio.
Generating code works there: the work is committed to a work-session branch and merged into the project's
default branch when a person accepts it. Studio cannot publish branches or open pull requests from it.

Use it to try a model. Connect a repository before a team relies on the generated code.

What decides is the repository the application uses, not the project alone. An application follows the
project's repository unless it has a separate one (see below): an application with its own GitHub repository
publishes even when the project is local only, and an application set to a local repository does not publish
even when the project is connected. Check the application's setting first, then the project's.

## Connect the team's repository

Two steps, each with its own permission. One person who holds both can do both:

1. **Once per GitHub account that holds code.** A maintainer of the Studio organization connects GitHub
   under Organization settings, Integrations, Source Control. This installs the Studio GitHub App on the
   GitHub organization or account that holds the code, so that maintainer must be allowed to install GitHub
   Apps there, or must ask its GitHub owner to approve the installation. Code in several GitHub
   organizations or accounts needs one connection each. Which repositories an installation can reach is
   decided on GitHub.
2. **Per project.** A person who may change the project's settings opens Project Settings, Source control,
   chooses GitHub as the provider, then the installation and the repository, and selects Connect repository.

Connecting does not make generation publish by itself. A generation run commits to a work-session branch
and stops at **Ready to publish**; nothing is on GitHub yet. A person reviews the work in Studio and selects
**Publish**. Only then does Studio push the branch and, by default, open a pull request. Never report
generated work as pushed, or a pull request as open, before a person has published it.

An application whose publication mode (Application Settings) is "Push a branch only" gets the branch and no
pull request when it is published: the work stays ready for review until a person completes or abandons it
in Studio. The mode applies to new work sessions only. The same connection lets a board keep
its model in step with the repository (`cratis-screenplay-onboard-workspace`, `references/studio.md`).

Studio works through the GitHub App installation. It keeps no personal access token and no Git credentials of
its own, so never ask a person for a token to give to Studio.

When a repository is missing from the list, check in this order before asking for anything on GitHub:

1. Is the right installation selected? An organization can have several, each for another GitHub account.
2. Did Studio list the installation's repositories at all? The picker shows the same "no repositories"
   message when the listing failed as when it returned nothing, so the message alone proves neither. Studio
   refuses to list for an installation that is not connected to this Studio organization, whatever GitHub
   allows. Confirm that the installation is listed under this organization's Source Control and that the
   person may change the project's settings. Connecting GitHub again does not help when the installation
   belongs to another Studio organization: Studio will not take it over.
3. Only when the listing succeeded and the repository is absent: a GitHub owner widens the installation's
   repository access on GitHub.

When the project reports that the installation must be reapproved
or is no longer available, that is also fixed on GitHub (or by reconnecting), not in the model or the code.

Disconnecting returns the project to its local repository; what was already pushed stays on GitHub.

## One application in its own repository or folder

A project's applications use the project's repository by default. Per application, in Application Settings:

- **Base path** (Repository tab): the folder inside the repository where the application lives. Set it when
  several applications share one repository.
- **A separate repository** (Source control tab): give one application its own repository. Studio refuses
  the change while the application has active work sessions; complete or abandon them first.

## Which arrangement when

| Situation | Arrangement |
| --- | --- |
| Trying a model, no team review yet | The repository Studio keeps (no connection) |
| A team reviews and merges generated code | Connect GitHub and choose the project's repository. The default for real work |
| Several applications in one repository | One project repository, a base path per application |
| One application is owned or released apart from the others | A separate repository for that application |
| The code is hosted on GitLab or Azure DevOps | Edge case, not fully supported yet. The repository can be named in the project from a connection the organization made, but Studio cannot push generated code, open merge requests, sync boards or run builds there. Say so; do not plan on pull requests from Studio |

## Anti-patterns

- Expecting a pull request from an application whose repository is local, whose publication mode is
  branch only, or whose generated work no person has published yet. Judging this from the project's setting without checking the application's.
- Handing Studio a personal access token, or storing one in the repository, to make publishing work.
- Changing the repository or base path of an application while it has open work sessions.
- Asking a GitHub owner for wider repository access before checking that the right installation is selected
  and that Studio could list its repositories.
