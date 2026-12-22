# ObsA_Sparse: 1 CSV file(s), 100 episode(s)
# ObsB_Shaped: 1 CSV file(s), 100 episode(s)

| Metric | ObsA Sparse (+1 target / -1 obstacle / -1 fall / -0.001 step) | ObsB Shaped (proximity penalty -0.002/step if gap < 0.55) |
| :--- | ---: | ---: |
| Total Episodes | 100 | 100 |
| Success Rate (%) | 91.0 | 94.0 |
| Obstacle Hit Rate (%) | 3.0 | 2.0 |
| Fall Rate (%) | 0.0 | 0.0 |
| Timeout Rate (%) | 6.0 | 4.0 |
| Avg Steps (success only) | 96.25 | 102.76 |
| Avg Min Clearance | 0.835 | 0.836 |
| Avg Cumulative Reward | 0.7466 | 0.7879 |
| Final Reward | 0.9360 | 0.9400 |

## TensorBoard latest scalars

### ObsA_Sparse
| Tag | Latest |
| :--- | ---: |
| Environment/Cumulative Reward | 0.8258 |
| Environment/Episode Length | 19.7135 |
| Losses/Policy Loss | 0.0468 |
| Losses/Value Loss | 0.0415 |
| Policy/Beta | 0.0001 |
| Policy/Entropy | 1.3120 |
| Policy/Epsilon | 0.1011 |
| Policy/Extrinsic Reward | 0.8258 |
| Policy/Extrinsic Value Estimate | 0.7995 |
| Policy/Learning Rate | 0.0000 |

### ObsB_Shaped
| Tag | Latest |
| :--- | ---: |
| Environment/Cumulative Reward | 0.8106 |
| Environment/Episode Length | 19.5015 |
| Losses/Policy Loss | 0.0474 |
| Losses/Value Loss | 0.0465 |
| Policy/Beta | 0.0001 |
| Policy/Entropy | 1.3155 |
| Policy/Epsilon | 0.1010 |
| Policy/Extrinsic Reward | 0.8106 |
| Policy/Extrinsic Value Estimate | 0.7819 |
| Policy/Learning Rate | 0.0000 |
