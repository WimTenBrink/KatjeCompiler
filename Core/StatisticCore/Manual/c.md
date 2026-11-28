# StatisticCore for C

The C binding exposes the runtime functions directly as `rb_stat_*` functions and distribution constants as `STAT_NORMAL`, `STAT_BINOMIAL`, and `STAT_POISSON`. Include the standard headers you use (for example, `<stdio.h>` for output); the runtime implementation is composed into the generated C source when these functions are referenced.

Create datasets with `rb_stat_data_create()`, append values using `rb_stat_data_add(handle, value)`, and release them with `rb_stat_data_destroy(handle)`. A dataset holds up to 8192 values and at most 16 datasets may be active. Status functions return zero on failure; invalid numeric results are NaN.

Univariate summaries include `rb_stat_mean`, `rb_stat_median`, `rb_stat_variance`, and `rb_stat_std_dev`. Variance and standard deviation take 0 for population or 1 for sample. The API also supports paired data operations, regression and fitting, interpolation, Welch and chi-square tests, probability distributions, sampling, moving averages, autocorrelation, and quadratic roots. See the runtime binding reference for the complete function signatures and limits.
