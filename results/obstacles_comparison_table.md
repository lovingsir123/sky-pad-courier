# ObsA_Sparse: 1 CSV file(s), 100 episode(s)
# ObsB_Shaped: 1 CSV file(s), 100 episode(s)
# ObsC_Neutral: 1 CSV file(s), 100 episode(s)

| Metric | ObsA Sparse (+1 target / -1 obstacle / -1 fall / -0.001 step) | ObsB Shaped (proximity penalty -0.002/step if gap < 0.55) | ObsC Neutral (fall -3, progress shaping +0.05) |
| :--- | ---: | ---: | ---: |
| Total Episodes | 100 | 100 | 100 |
| Success Rate (%) | 91.0 | 94.0 | 86.0 |
| Obstacle Hit Rate (%) | 3.0 | 3.0 | 14.0 |
| Fall Rate (%) | 0.0 | 0.0 | 0.0 |
| Timeout Rate (%) | 6.0 | 3.0 | 0.0 |
| Avg Steps (success only) | 96.25 | 83.41 | 85.60 |
| Avg Min Clearance | 0.835 | 0.921 | 0.555 |
| Avg Cumulative Reward | 0.7466 | 0.8064 | 0.8303 |
| Final Reward | 0.9360 | 0.7770 | 1.1491 |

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

### ObsC_Neutral
| Tag | Latest |
| :--- | ---: |
| Environment/Cumulative Reward | 0.9788 |
| Environment/Episode Length | 20.2134 |
| Losses/Policy Loss | 0.0515 |
| Losses/Value Loss | 0.0921 |
| Policy/Beta | 0.0001 |
| Policy/Entropy | 1.2692 |
| Policy/Epsilon | 0.1011 |
| Policy/Extrinsic Reward | 0.9788 |
| Policy/Extrinsic Value Estimate | 0.8740 |
| Policy/Learning Rate | 0.0000 |
