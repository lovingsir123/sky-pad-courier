# ExpA_Baseline: 1 CSV file(s), 100 episode(s)
# ExpB_Modified: 1 CSV file(s), 100 episode(s)

| Metric | Training A (Baseline, step -0.001) | Training B (Modified, step -0.005) |
| :--- | ---: | ---: |
| Total Episodes | 100 | 100 |
| Success Rate (%) | 26.0 | 62.0 |
| Fall Rate (%) | 5.0 | 38.0 |
| Timeout Rate (%) | 69.0 | 0.0 |
| Avg Steps (success only) | 143.12 | 63.94 |
| Avg Cumulative Reward | -0.1818 | -0.1408 |
| Final Reward | -0.5000 | 0.7000 |

## TensorBoard latest scalars

### ExpA_Baseline
| Tag | Latest |
| :--- | ---: |
| Environment/Cumulative Reward | -0.1414 |
| Environment/Episode Length | 71.3696 |
| Losses/Policy Loss | 0.0702 |
| Losses/Value Loss | 0.0146 |
| Policy/Beta | 0.0001 |
| Policy/Entropy | 1.3907 |
| Policy/Epsilon | 0.1009 |
| Policy/Extrinsic Reward | -0.1414 |
| Policy/Extrinsic Value Estimate | -0.2921 |
| Policy/Learning Rate | 0.0000 |

### ExpB_Modified
| Tag | Latest |
| :--- | ---: |
| Environment/Cumulative Reward | -0.1077 |
| Environment/Episode Length | 15.3617 |
| Losses/Policy Loss | 0.0732 |
| Losses/Value Loss | 0.0509 |
| Policy/Beta | 0.0001 |
| Policy/Entropy | 1.3593 |
| Policy/Epsilon | 0.1010 |
| Policy/Extrinsic Reward | -0.1077 |
| Policy/Extrinsic Value Estimate | 0.0515 |
| Policy/Learning Rate | 0.0000 |
