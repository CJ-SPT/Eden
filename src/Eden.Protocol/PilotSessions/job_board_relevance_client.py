"""Use the pinned Opportunities baseline for career goals Eden does not host."""


def install_job_board_relevance():
    from jobboard.client import relevance_profile

    if getattr(relevance_profile._get_score_from_acp, '_eden_job_board_relevance', False):
        return

    def get_baseline_career_scores():
        tags = relevance_profile.ContentTags
        return dict.fromkeys((tags.career_path_explorer, tags.career_path_enforcer,
                              tags.career_path_industrialist, tags.career_path_soldier_of_fortune), 1)

    get_baseline_career_scores._eden_job_board_relevance = True
    relevance_profile._get_score_from_acp = get_baseline_career_scores


install_job_board_relevance()
